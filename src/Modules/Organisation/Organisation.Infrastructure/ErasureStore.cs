using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence.Configurations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>The erasure log in the module's database.</summary>
public sealed class ErasureStore(OrganisationDbContext context) : IErasureStore
{
    private readonly OrganisationDbContext context = context;

    public void Add(Erasure erasure) => context.Add(erasure);

    public Task<Erasure?> LoadAsync(
        ErasureId id,
        CancellationToken cancellationToken) =>
        context.Set<Erasure>().SingleOrDefaultAsync(erasure => erasure.Id == id, cancellationToken);

    public Task<Erasure?> FindAsync(
        ErasureId id,
        CancellationToken cancellationToken) =>
        context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(
            erasure => erasure.Id == id,
            cancellationToken);

    /// <summary>Only a pending erasure holds its person, and the unique index keeps it to one per person.</summary>
    public Task<Erasure?> FindPendingForAsync(
        PersonId person,
        CancellationToken cancellationToken) =>
        context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(
            erasure => EF.Property<PersonId?>(erasure, ErasureConfiguration.Person) == person,
            cancellationToken);

    /// <summary>
    /// Takes a transaction-scoped advisory lock on the requester, which ends with the transaction, committed or rolled
    /// back. A second request by the same actor waits here, and its count, read after the first commit, includes the
    /// first's erasure (#514's review).
    /// </summary>
    public Task<Result<Unit, LostRace>> HoldRequesterAsync(
        PersonId requestedBy,
        CancellationToken cancellationToken) =>
        HoldAsync(ErasureLocks.RequesterKey(requestedBy), cancellationToken);

    /// <summary>Takes the person's transaction-scoped advisory lock (#513).</summary>
    public Task<Result<Unit, LostRace>> HoldPersonAsync(
        PersonId person,
        CancellationToken cancellationToken) =>
        HoldAsync(ErasureLocks.PersonKey(person), cancellationToken);

    /// <summary>Takes each address's transaction-scoped advisory lock once, in ascending order of its recipient id (#513).</summary>
    public async Task<Result<Unit, LostRace>> HoldAddressesAsync(
        IReadOnlyCollection<EmailAddress> addresses,
        CancellationToken cancellationToken)
    {
        Ensure.That(addresses).IsNotNull();

        foreach (var address in addresses.Distinct().OrderBy(address => InvitationRecipientId.For(address).Value))
        {
            var held = await HoldAsync(ErasureLocks.AddressKey(address), cancellationToken);
            if (held is LostRace race) return race;
        }

        return Unit.Value;
    }

    /// <summary>
    /// Driven from the pending erasures, a handful, through their filtered unique index on the person, then the
    /// memberships by their person (#513).
    /// </summary>
    public Task<bool> IsPendingForAddressAsync(
        PharmacyId pharmacy,
        EmailAddress address,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(address).IsNotNull();

        return context.Set<Erasure>().AsNoTracking().AnyAsync(
            erasure => EF.Property<PersonId?>(erasure, ErasureConfiguration.Person) != null
                && context.Set<Membership>().Any(membership =>
                    EF.Property<PersonId?>(membership, MembershipConfiguration.Person)
                        == EF.Property<PersonId?>(erasure, ErasureConfiguration.Person)
                    && EF.Property<EmailAddress?>(membership, MembershipConfiguration.Email) == address)
                && context.Set<Membership>().Any(membership =>
                    EF.Property<PersonId?>(membership, MembershipConfiguration.Person)
                        == EF.Property<PersonId?>(erasure, ErasureConfiguration.Person)
                    && EF.Property<PharmacyId>(membership, MembershipConfiguration.PharmacyId) == pharmacy),
            cancellationToken);
    }

    public Task<int> CountRequestedByAsync(
        PersonId requestedBy,
        Timestamp since,
        CancellationToken cancellationToken) =>
        context.Set<Erasure>().AsNoTracking().CountAsync(
            erasure => erasure.RequestedBy == requestedBy && erasure.RequestedAt > since,
            cancellationToken);

    /// <summary>
    /// Begins the unit of work's transaction if none is open and takes the key's transaction-scoped advisory lock, which
    /// ends with the transaction, committed or rolled back. The wait is bounded by <see cref="InvitationMailRows.LockTimeout"/>,
    /// as the invitation's rows are, for this statement alone: the transaction's own <c>lock_timeout</c> is put back once
    /// the lock is held, so the command's later statements wait as they did before. A wait past it fails with 55P03,
    /// answered as a lost race (<see cref="SaveDeadlocked"/>); the transaction is broken then, and the caller rolls it back.
    /// </summary>
    private async Task<Result<Unit, LostRace>> HoldAsync(
        string key,
        CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var previous = await context.Database.SqlQueryRaw<string>("SELECT current_setting('lock_timeout') AS \"Value\"").SingleAsync(cancellationToken);
            await context.Database.ExecuteSqlRawAsync(
                "SET LOCAL lock_timeout = '" + InvitationMailRows.LockTimeout + "'",
                cancellationToken);
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
                cancellationToken);
            await context.Database.ExecuteSqlAsync(
                $"SELECT set_config('lock_timeout', {previous}, true)",
                cancellationToken);
        }
        catch (Exception exception) when (InvitationMailRows.TimedOut(exception) is { } timedOut)
        {
            return LostRaces.Deadlocked(timedOut.SqlState);
        }

        return Unit.Value;
    }
}
