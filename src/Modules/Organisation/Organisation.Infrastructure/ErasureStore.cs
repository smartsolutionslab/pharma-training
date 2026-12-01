using Microsoft.EntityFrameworkCore;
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

    public async Task<Option<Erasure>> LoadAsync(ErasureId id, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().SingleOrDefaultAsync(erasure => erasure.Id == id, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    public async Task<Option<Erasure>> FindAsync(ErasureId id, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(erasure => erasure.Id == id, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    /// <summary>Only a pending erasure holds its person, and the unique index keeps it to one per person.</summary>
    public async Task<Option<Erasure>> FindPendingForAsync(PersonId person, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(erasure => erasure.Person == person, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    /// <summary>
    /// Takes a transaction-scoped advisory lock on the requester, which ends with the transaction, committed or rolled
    /// back. A second request by the same actor waits here, and its count, read after the first commit, includes the
    /// first's erasure (#514's review).
    /// </summary>
    public Task HoldRequesterAsync(PersonId requestedBy, CancellationToken cancellationToken) =>
        HoldAsync(ErasureLocks.RequesterKey(requestedBy), cancellationToken);

    /// <summary>Takes the person's transaction-scoped advisory lock (#513).</summary>
    public Task HoldPersonAsync(PersonId person, CancellationToken cancellationToken) =>
        HoldAsync(ErasureLocks.PersonKey(person), cancellationToken);

    /// <summary>Takes each address's transaction-scoped advisory lock once, in ascending order of its recipient id (#513).</summary>
    public async Task HoldAddressesAsync(IReadOnlyCollection<EmailAddress> addresses, CancellationToken cancellationToken)
    {
        Ensure.That(addresses).IsNotNull();

        foreach (var address in addresses.Distinct().OrderBy(address => InvitationRecipientId.For(address).Value))
        {
            await HoldAsync(ErasureLocks.AddressKey(address), cancellationToken);
        }
    }

    /// <summary>
    /// Driven from the pending erasures, a handful, through their filtered unique index on the person, then the
    /// memberships by their person (#513).
    /// </summary>
    public Task<bool> IsPendingForAddressAsync(PharmacyId pharmacy, EmailAddress address, CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(address).IsNotNull();

        return context.Set<Erasure>().AsNoTracking().AnyAsync(
            erasure => erasure.Person != null
                && context.Set<Membership>().Any(membership => membership.Person == erasure.Person && membership.Email == address)
                && context.Set<Membership>().Any(membership => membership.Person == erasure.Person
                    && EF.Property<PharmacyId>(membership, MembershipConfiguration.PharmacyId) == pharmacy),
            cancellationToken);
    }

    public Task<int> CountRequestedByAsync(PersonId requestedBy, Timestamp since, CancellationToken cancellationToken) =>
        context.Set<Erasure>().AsNoTracking().CountAsync(erasure => erasure.RequestedBy == requestedBy && erasure.RequestedAt > since, cancellationToken);

    /// <summary>
    /// Begins the unit of work's transaction if none is open and takes the key's transaction-scoped advisory lock, which
    /// ends with the transaction, committed or rolled back.
    /// </summary>
    private async Task HoldAsync(string key, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
        }

        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }
}
