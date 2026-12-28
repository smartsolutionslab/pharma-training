using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;

/// <summary>
/// The members, the changes and the endings of memberships. The module's unit of work saves what is added; nothing is
/// ever updated but a name a person's erasure forgets (#115), a change being a row of its own, so two deliveries of one
/// event race only on its primary key. A person's memberships in a pharmacy are held under a transaction-scoped
/// advisory lock of their own, <c>compliance.person-in-pharmacy:{person}:{pharmacy}</c>, waited for at most
/// <see cref="HoldTimeout"/> (docs/adr/0065); Compliance's erasure hold, <c>compliance.person:{person}</c>, is another.
/// </summary>
public sealed partial class MemberStore(
    ComplianceDbContext context,
    ILogger<MemberStore> logger) : IMemberStore
{
    /// <summary>
    /// The longest a hold waits for another transaction that holds the same person in the pharmacy, the bound
    /// Organisation's holds use (docs/adr/0036).
    /// </summary>
    private static readonly TimeSpan HoldTimeout = TimeSpan.FromSeconds(5);

    public Task<bool> ExistsAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken) =>
        context.Set<Member>().AnyAsync(member => member.Id == membership, cancellationToken);

    public void Add(Member member) => context.Add(member);

    public Task<bool> IsEndedAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken) =>
        context.Set<MembershipEnding>().AnyAsync(ending => ending.Id == membership, cancellationToken);

    public void Add(MembershipEnding ending) => context.Add(ending);

    public Task<bool> HasChangeAsync(
        MembershipIdentifier membership,
        MembershipVersion version,
        CancellationToken cancellationToken) =>
        context.Set<MembershipChange>().AnyAsync(
            change => change.Membership == membership && change.Version == version,
            cancellationToken);

    public void Add(MembershipChange change) => context.Add(change);

    public async Task<IReadOnlyList<Member>> MembersOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken) =>
        await context.Set<Member>()
            .Where(member => member.Person == person)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MembershipChange>> ChangesOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken) =>
        await context.Set<MembershipChange>()
            .Where(change => change.Person == person)
            .ToListAsync(cancellationToken);

    public Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsAsync(
        PersonIdentifier person,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        CurrentAsync(
            Active().Where(member => member.Person == person && member.Pharmacy == pharmacy),
            cancellationToken);

    public Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        CurrentAsync(Active().Where(member => member.Pharmacy == pharmacy), cancellationToken);

    public async Task<IReadOnlySet<PersonIdentifier>> ActiveMembersAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken)
    {
        Ensure.That(persons).IsNotNull();

        List<PersonIdentifier> asked = [.. persons];
        var found = await Active()
            .Where(member => member.Pharmacy == pharmacy && asked.Contains(member.Person))
            .Select(member => member.Person)
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    /// <summary>
    /// Begins the context's transaction when none is open (the unit of work commits it; disposing the context rolls
    /// it back) and takes each distinct person's lock in the pharmacy in ascending order of the person's id, so two
    /// holders of overlapping persons cannot deadlock. A wait past <see cref="HoldTimeout"/> (55P03), or a hold
    /// PostgreSQL ends as a deadlock (40P01), answers <see cref="SaveDeadlocked"/> and is logged as a warning naming the
    /// SqlState and the pharmacy, as a save that lost a race is; every other failure is thrown. The warning never names
    /// the person, and the exception is not attached to it, since the lock's key holds the person's id.
    /// </summary>
    public async Task<Result<Unit, LostRace>> HoldMembershipsAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(persons).IsNotNull();

        if (context.Database.CurrentTransaction is null)
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            foreach (var person in persons.Distinct().OrderBy(person => person.Value))
            {
                await context.Database.HoldAdvisoryLockAsync(
                    $"compliance.person-in-pharmacy:{person.Value:D}:{pharmacy.Value:D}",
                    HoldTimeout,
                    cancellationToken);
            }
        }
        catch (Exception exception) when (Ended(exception) is { } ended)
        {
            LogHoldEnded(logger, ended.SqlState, pharmacy.Value);
            return LostRaces.Deadlocked(ended.SqlState);
        }

        return Unit.Value;
    }

    /// <summary>
    /// The lock timeout (55P03) or the deadlock (40P01) that ended a hold, however it is wrapped; none for any other
    /// failure.
    /// </summary>
    private static PostgresException? Ended(Exception exception) => exception switch
    {
        PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable or PostgresErrorCodes.DeadlockDetected } ended => ended,
        { InnerException: { } inner } => Ended(inner),
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "PostgreSQL ended a hold of persons in pharmacy {Pharmacy} with SqlState {SqlState}; answered as a lost race.")]
    private static partial void LogHoldEnded(
        ILogger logger,
        string sqlState,
        Guid pharmacy);

    /// <summary>The members, each with its changes, as they stand now.</summary>
    private async Task<IReadOnlyList<CurrentMembership>> CurrentAsync(
        IQueryable<Member> active,
        CancellationToken cancellationToken)
    {
        var members = await active.ToListAsync(cancellationToken);
        var changes = await context.Set<MembershipChange>()
            .AsNoTracking()
            .Where(change => active.Any(member => member.Id == change.Membership))
            .ToListAsync(cancellationToken);
        return [.. members.Select(member => CurrentMembership.Of(
            member,
            [.. changes.Where(change => change.Membership == member.Id)]))];
    }

    /// <summary>The members whose membership has not ended, read without tracking.</summary>
    private IQueryable<Member> Active() =>
        context.Set<Member>()
            .AsNoTracking()
            .Where(member => !context.Set<MembershipEnding>().Any(ending => ending.Id == member.Id));
}
