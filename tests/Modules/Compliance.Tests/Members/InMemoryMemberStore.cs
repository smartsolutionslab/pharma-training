using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Members;

/// <summary>
/// The members, the endings and the changes of memberships in memory, and the module's unit of work over them: what is added is
/// stored only once committed. A hold of persons in a pharmacy is recorded, in the order of the calls, and answers that it
/// waited past its lock timeout while <see cref="HoldsTimeOut"/> is set (docs/adr/0065); it is given only after the work
/// <see cref="NextHoldWaitsFor"/> names, once, has finished.
/// </summary>
internal sealed class InMemoryMemberStore : IMemberStore, IErasedPersonStore, IComplianceUnitOfWork
{
    private readonly List<Member> addedMembers = [];
    private readonly List<MembershipEnding> addedEndings = [];
    private readonly List<MembershipChange> addedChanges = [];
    private readonly List<ErasedPerson> addedErasedPersons = [];
    private readonly List<IntegrationEvent> queued = [];

    public List<Member> Members { get; } = [];

    public List<MembershipEnding> Endings { get; } = [];

    public List<MembershipChange> Changes { get; } = [];

    public List<ErasedPerson> ErasedPersons { get; } = [];

    /// <summary>What was published, once the unit of work committed.</summary>
    public List<IntegrationEvent> Published { get; } = [];

    public int Commits { get; private set; }

    /// <summary>What a consumer asked of the person, in order: <c>hold</c> and <c>is-erased</c>.</summary>
    public List<string> PersonCalls { get; } = [];

    /// <summary>
    /// What was asked of the memberships, in order: <c>hold</c>, and the reads <c>is-ended</c>,
    /// <c>active-memberships</c> and <c>active-members</c>.
    /// </summary>
    public List<string> MembershipCalls { get; } = [];

    /// <summary>Each person held in a pharmacy, once per person a hold was given.</summary>
    public List<(PharmacyIdentifier Pharmacy, PersonIdentifier Person)> HeldMemberships { get; } = [];

    /// <summary>While set, a hold waits past its lock timeout: it answers <c>SaveDeadlocked</c> (55P03) and holds nobody.</summary>
    public bool HoldsTimeOut { get; set; }

    /// <summary>
    /// The work of another transaction that holds the same persons in the pharmacy, up to its commit: the next hold waits
    /// for it, as PostgreSQL makes a hold wait for the transaction holding the key, and is given once it has finished. It
    /// is taken when that hold is asked for, so it runs once, and a hold it asks for itself does not wait.
    /// </summary>
    public Func<Task>? NextHoldWaitsFor { get; set; }

    public Task<bool> ExistsAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken) =>
        Task.FromResult(Members.Any(member => member.Id == membership));

    public void Add(Member member) => addedMembers.Add(member);

    public Task<bool> IsEndedAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken)
    {
        MembershipCalls.Add("is-ended");
        return Task.FromResult(Endings.Any(ending => ending.Id == membership));
    }

    public void Add(MembershipEnding ending) => addedEndings.Add(ending);

    public Task<bool> HasChangeAsync(
        MembershipIdentifier membership,
        MembershipVersion version,
        CancellationToken cancellationToken) =>
        Task.FromResult(Changes.Any(change => change.Membership == membership && change.Version == version));

    public void Add(MembershipChange change) => addedChanges.Add(change);

    public Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsAsync(
        PersonIdentifier person,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken)
    {
        MembershipCalls.Add("active-memberships");
        IReadOnlyList<CurrentMembership> active =
        [
            .. Members
                .Where(member => member.Person == person && member.Pharmacy == pharmacy && !Endings.Any(ending => ending.Id == member.Id))
                .Select(member => CurrentMembership.Of(
                    member,
                    [.. Changes.Where(change => change.Membership == member.Id)])),
        ];
        return Task.FromResult(active);
    }

    public Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CurrentMembership> active =
        [
            .. Members
                .Where(member => member.Pharmacy == pharmacy && !Endings.Any(ending => ending.Id == member.Id))
                .Select(member => CurrentMembership.Of(
                    member,
                    [.. Changes.Where(change => change.Membership == member.Id)])),
        ];
        return Task.FromResult(active);
    }

    public Task<IReadOnlySet<PersonIdentifier>> ActiveMembersAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken)
    {
        MembershipCalls.Add("active-members");
        IReadOnlySet<PersonIdentifier> active = Members
            .Where(member => member.Pharmacy == pharmacy && persons.Contains(member.Person) && !Endings.Any(ending => ending.Id == member.Id))
            .Select(member => member.Person)
            .ToHashSet();
        return Task.FromResult(active);
    }

    /// <summary>The stored instances themselves, so what the caller changes is "tracked" and stays changed.</summary>
    public Task<IReadOnlyList<Member>> MembersOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Member> found = [.. Members.Where(member => member.Person == person)];
        return Task.FromResult(found);
    }

    /// <summary>The stored instances themselves, so what the caller changes is "tracked" and stays changed.</summary>
    public Task<IReadOnlyList<MembershipChange>> ChangesOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<MembershipChange> found = [.. Changes.Where(change => change.Person == person)];
        return Task.FromResult(found);
    }

    /// <summary>
    /// Records the hold and each person given, in the pharmacy, once the work <see cref="NextHoldWaitsFor"/> names has
    /// finished; while <see cref="HoldsTimeOut"/> is set, answers that it waited past its lock timeout and holds nobody.
    /// </summary>
    public async Task<Result<Unit, LostRace>> HoldMembershipsAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken)
    {
        MembershipCalls.Add("hold");
        if (HoldsTimeOut) return LostRaces.Deadlocked("55P03");

        if (NextHoldWaitsFor is { } holder)
        {
            NextHoldWaitsFor = null;
            await holder();
        }

        HeldMemberships.AddRange(persons.Select(person => (pharmacy, person)));
        return Unit.Value;
    }

    public Task HoldAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        PersonCalls.Add("hold");
        return Task.CompletedTask;
    }

    public Task<bool> IsErasedAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        PersonCalls.Add("is-erased");
        return Task.FromResult(ErasedPersons.Any(erased => erased.Person == person));
    }

    public void Add(ErasedPerson erased) => addedErasedPersons.Add(erased);

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        queued.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Members.AddRange(addedMembers);
        addedMembers.Clear();
        Endings.AddRange(addedEndings);
        addedEndings.Clear();
        Changes.AddRange(addedChanges);
        addedChanges.Clear();
        ErasedPersons.AddRange(addedErasedPersons);
        addedErasedPersons.Clear();
        Published.AddRange(queued);
        queued.Clear();
        Commits++;
        return Task.CompletedTask;
    }
}
