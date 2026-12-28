using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// The pharmacies table in memory, with the invitation recipients and senders tables (#265), and the module's unit of
/// work over them: what is added is stored, and what is published is sent, only once committed. <see cref="LoseNextCommit"/> makes the next <see cref="TryCommitAsync"/>
/// lose a race, as a save does whose pharmacy another save changed since it was loaded; <see cref="FailNextCommit"/>
/// makes the next <see cref="CommitAsync"/> throw, as <c>CommitAsync</c> lets a lost race through;
/// <see cref="FailNextFind"/> makes the next no-tracking read (<see cref="FindAsync"/>) throw, as a dropped connection
/// does, while <see cref="LoadAsync"/> still loads. It keeps the erasure log too (#115), so an erasure is stored with the
/// changes of its command's commit and not before; recipients and senders a command removes are gone only once committed.
/// </summary>
internal sealed class InMemoryPharmacyStore : IPharmacyStore, IInvitationRecipientStore, IInvitationSenderStore, IErasureStore, IOrganisationUnitOfWork
{
    private static readonly LostRace LockTimedOut = new SaveDeadlocked("55P03");

    private readonly List<Pharmacy> added = [];
    private readonly List<InvitationRecipient> addedRecipients = [];
    private readonly List<InvitationSender> addedSenders = [];
    private readonly List<Erasure> addedErasures = [];
    private readonly List<InvitationRecipientIdentifier> removedRecipients = [];
    private readonly List<PersonIdentifier> removedSenders = [];
    private readonly List<IntegrationEvent> queued = [];

    private bool loseNextCommit;
    private bool timeOutNextRecipientLock;
    private bool timeOutNextSenderLock;

    private LostRace how = new VersionMovedOn();
    private Exception? failNextCommit;
    private Exception? failNextFind;
    private Action? onCommit;

    public List<Pharmacy> Stored { get; } = [];

    public List<IntegrationEvent> Published { get; } = [];

    public List<InvitationRecipient> StoredRecipients { get; } = [];

    public List<InvitationSender> StoredSenders { get; } = [];

    public List<Erasure> StoredErasures { get; } = [];

    /// <summary>What the handler did with the erasure log's requesters, in order: "hold" and "count" (#514's review).</summary>
    public List<string> RequesterSteps { get; } = [];

    /// <summary>
    /// What the handler did with the erasure log's holds and lookups and the person's pharmacies, in order (#513):
    /// "hold person", "find pending", "hold addresses &lt;a,b&gt;" (in the order the store holds them), "pending address"
    /// and "load".
    /// </summary>
    public List<string> ErasureSteps { get; } = [];

    /// <summary>
    /// Whether every erasure hold waits past the lock timeout, as a hold another transaction keeps longer would (#513's
    /// review). It still records its step.
    /// </summary>
    public bool HoldsTimeOut { get; set; }

    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public void Add(Pharmacy pharmacy) => added.Add(pharmacy);

    /// <summary>
    /// The stored recipient itself, so what a command changes on it is what the next read finds once committed; an
    /// address with none gets a new one, <see cref="InvitationRecipient.NotYetMailed"/>, stored only once committed, as
    /// the database's row inserted in the command's transaction is. After <see cref="TimeOutNextRecipientLock"/> it
    /// answers a lock timeout instead and discards what the command did, as its transaction is ended.
    /// </summary>
    public Task<Result<InvitationRecipient, LostRace>> LoadForMailAsync(
        EmailAddress address,
        CancellationToken cancellationToken)
    {
        if (timeOutNextRecipientLock)
        {
            timeOutNextRecipientLock = false;
            Discard();
            return Task.FromResult<Result<InvitationRecipient, LostRace>>(LockTimedOut);
        }

        var id = InvitationRecipientIdentifier.For(address);
        if ((StoredRecipients.SingleOrDefault(recipient => recipient.Id == id) ?? addedRecipients.SingleOrDefault(recipient => recipient.Id == id)) is { } known)
        {
            return Task.FromResult<Result<InvitationRecipient, LostRace>>(known);
        }

        var created = InvitationRecipient.NotYetMailed(address);
        addedRecipients.Add(created);
        return Task.FromResult<Result<InvitationRecipient, LostRace>>(created);
    }

    public void Add(Erasure erasure) => addedErasures.Add(erasure);

    /// <summary>The stored erasure itself, so what a command changes on it is what the next read finds once committed.</summary>
    public Task<Erasure?> LoadAsync(
        ErasureIdentifier id,
        CancellationToken cancellationToken) => Task.FromResult(LookupErasure(id));

    public Task<Erasure?> FindAsync(
        ErasureIdentifier id,
        CancellationToken cancellationToken) => Task.FromResult(LookupErasure(id));

    /// <summary>The one stored erasure that still holds the person, as the database's unique index filtered to pending ones finds it (#514).</summary>
    public Task<Erasure?> FindPendingForAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        ErasureSteps.Add("find pending");
        return Task.FromResult(StoredErasures.SingleOrDefault(erasure => erasure.Person() == person));
    }

    /// <summary>Holds the person until the unit of work ends (#513); here it only records the step.</summary>
    public Task<Result<Unit, LostRace>> HoldPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        ErasureSteps.Add("hold person");
        return Task.FromResult(Held());
    }

    /// <summary>
    /// Holds each address until the unit of work ends, once each, in ascending order of its recipient id, as the database's
    /// store takes them (#513); here it only records the step, naming the addresses in that order.
    /// </summary>
    public Task<Result<Unit, LostRace>> HoldAddressesAsync(
        IReadOnlyCollection<EmailAddress> addresses,
        CancellationToken cancellationToken)
    {
        var held = addresses.Distinct().OrderBy(address => InvitationRecipientIdentifier.For(address).Value).Select(address => address.Value);
        ErasureSteps.Add($"hold addresses {string.Join(',', held)}");
        return Task.FromResult(Held());
    }

    /// <summary>
    /// Whether a stored pending erasure's person holds the address on one of their memberships, in any pharmacy, and is or
    /// was a member of the pharmacy (#513).
    /// </summary>
    public Task<bool> IsPendingForAddressAsync(
        PharmacyIdentifier pharmacy,
        EmailAddress address,
        CancellationToken cancellationToken)
    {
        ErasureSteps.Add("pending address");
        var memberships = Stored.SelectMany(stored => stored.Memberships.Select(membership => (Pharmacy: stored.Id, Membership: membership))).ToList();
        return Task.FromResult(StoredErasures.Any(erasure => erasure.Person() is { } person
            && memberships.Any(held => held.Membership.Person() == person && held.Membership.Email() == address)
            && memberships.Any(held => held.Membership.Person() == person && held.Pharmacy == pharmacy)));
    }

    /// <summary>The stored erasures the actor requested strictly after <paramref name="since"/>, whatever their confirmation (#514).</summary>
    public Task<RequestedErasureCount> CountRequestedByAsync(
        PersonIdentifier requestedBy,
        Timestamp since,
        CancellationToken cancellationToken)
    {
        RequesterSteps.Add("count");
        var count = StoredErasures.Count(erasure => erasure.RequestedBy == requestedBy && erasure.RequestedAt > since);
        return Task.FromResult(RequestedErasureCount.From(count));
    }

    public Task<Result<Unit, LostRace>> HoldRequesterAsync(
        PersonIdentifier requestedBy,
        CancellationToken cancellationToken)
    {
        RequesterSteps.Add("hold");
        return Task.FromResult(Held());
    }

    /// <summary>A hold as <see cref="HoldsTimeOut"/> says: the lost race of a wait past the lock timeout (55P03), or held.</summary>
    private Result<Unit, LostRace> Held()
    {
        if (HoldsTimeOut) return LostRaces.Deadlocked("55P03");

        return Unit.Value;
    }

    /// <summary>Every stored pharmacy where the person is or was a member: a membership of theirs, whatever its status (#513).</summary>
    public Task<IReadOnlyList<Pharmacy>> LoadWithMemberAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        ErasureSteps.Add("load");
        List<Pharmacy> withMember = [.. Stored.Where(pharmacy => pharmacy.Memberships.Any(membership => membership.Person() == person))];
        return Task.FromResult<IReadOnlyList<Pharmacy>>(withMember);
    }

    /// <summary>The distinct addresses of the person's stored memberships, in every pharmacy.</summary>
    public Task<IReadOnlyList<EmailAddress>> AddressesOfAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        List<EmailAddress> addresses = [.. Stored
            .SelectMany(pharmacy => pharmacy.Memberships)
            .Where(membership => membership.Person() == person && membership.Email() is not null)
            .Select(membership => membership.Email()!)
            .Distinct()];
        return Task.FromResult<IReadOnlyList<EmailAddress>>(addresses);
    }

    public Task RemoveAsync(
        InvitationRecipientIdentifier id,
        CancellationToken cancellationToken)
    {
        removedRecipients.Add(id);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(
        PersonIdentifier id,
        CancellationToken cancellationToken)
    {
        removedSenders.Add(id);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The stored sender itself, so what a command changes on it is what the next read finds once committed; a sender
    /// with none gets a new one, <see cref="InvitationSender.NotYetMailed"/>, stored only once committed, as the database's
    /// row inserted in the command's transaction is. After <see cref="TimeOutNextSenderLock"/> it answers a lock timeout
    /// instead and discards what the command did, as its transaction is ended.
    /// </summary>
    public Task<Result<InvitationSender, LostRace>> LoadForMailAsync(
        PersonIdentifier id,
        Timestamp now,
        CancellationToken cancellationToken)
    {
        if (timeOutNextSenderLock)
        {
            timeOutNextSenderLock = false;
            Discard();
            return Task.FromResult<Result<InvitationSender, LostRace>>(LockTimedOut);
        }

        if ((StoredSenders.SingleOrDefault(sender => sender.Id == id) ?? addedSenders.SingleOrDefault(sender => sender.Id == id)) is { } known)
        {
            return Task.FromResult<Result<InvitationSender, LostRace>>(known);
        }

        var created = InvitationSender.NotYetMailed(id, now);
        addedSenders.Add(created);
        return Task.FromResult<Result<InvitationSender, LostRace>>(created);
    }

    /// <summary>The next recipient loaded for a mail waits for its row past the lock timeout (55P03, #375).</summary>
    public void TimeOutNextRecipientLock() => timeOutNextRecipientLock = true;

    /// <summary>The next sender loaded for a mail waits for their row past the lock timeout (55P03, #375).</summary>
    public void TimeOutNextSenderLock() => timeOutNextSenderLock = true;

    public Task<Pharmacy?> FindAsync(
        PharmacyIdentifier id,
        CancellationToken cancellationToken)
    {
        if (failNextFind is { } failure)
        {
            failNextFind = null;
            return Task.FromException<Pharmacy?>(failure);
        }

        return Task.FromResult(Lookup(id));
    }

    /// <summary>The stored pharmacy with everyone's memberships: a caller that reads another's is caught against PostgreSQL only.</summary>
    public Task<Pharmacy?> FindWithoutOtherMembersAsync(
        PharmacyIdentifier id,
        PersonIdentifier person,
        CancellationToken cancellationToken) => FindAsync(id, cancellationToken);

    /// <summary>The stored pharmacy itself, so what a command changes on it is what the next read finds once committed.</summary>
    public Task<Pharmacy?> LoadAsync(
        PharmacyIdentifier id,
        CancellationToken cancellationToken) => Task.FromResult(Lookup(id));

    /// <summary>The one stored pharmacy whose memberships hold the hash, as the database's unique index on it finds it.</summary>
    public Task<Pharmacy?> LoadByInvitationAsync(
        InvitationTokenHash hash,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.SingleOrDefault(pharmacy => pharmacy.Memberships.Any(membership => membership.InvitationLinks.Any(link => link.Hash == hash))));

    public Task<PagedResult<MyPharmacyDto>> ListWithActiveMemberAsync(
        PersonIdentifier person,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        List<Pharmacy> members = [.. Stored
            .Where(pharmacy => pharmacy.Memberships.Any(membership => membership.Person() == person && membership.Status == MembershipStatus.Active))
            .OrderBy(pharmacy => pharmacy.Name.Value, StringComparer.Ordinal)
            .ThenBy(pharmacy => pharmacy.Id.Value)];
        List<MyPharmacyDto> mine = [.. members
            .Select(pharmacy => pharmacy.ToMyPharmacyDto(pharmacy.ActiveMembershipOf(person).ShouldNotBeNull()))];
        return Task.FromResult(PageOf(mine, page, pageSize));
    }

    /// <summary>The pharmacy's Active memberships, by name (ordinal), then id, a page at a time, with how many it has.</summary>
    public Task<PagedResult<PharmacyMemberDto>> ListActiveMembershipsAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        List<PharmacyMemberDto> members = [.. MembershipsOf(pharmacy, MembershipStatus.Active)
            .OrderBy(membership => membership.Active().Name.Value, StringComparer.Ordinal)
            .ThenBy(membership => membership.Id.Value)
            .Select(membership => membership.ToPharmacyMemberDto())];
        return Task.FromResult(PageOf(members, page, pageSize));
    }

    /// <summary>The pharmacy's Invited memberships, open or run out, by expiry, then id, a page at a time, with how many it has.</summary>
    public Task<PagedResult<PharmacyInvitationDto>> ListInvitedMembershipsAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        List<PharmacyInvitationDto> invited = [.. MembershipsOf(pharmacy, MembershipStatus.Invited)
            .OrderBy(membership => membership.Invited().ExpiresAt)
            .ThenBy(membership => membership.Id.Value)
            .Select(membership => membership.ToPharmacyInvitationDto())];
        return Task.FromResult(PageOf(invited, page, pageSize));
    }

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        queued.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        if (failNextCommit is { } failure)
        {
            failNextCommit = null;
            Discard();
            throw failure;
        }

        Stored.AddRange(added);
        added.Clear();
        StoredRecipients.AddRange(addedRecipients);
        addedRecipients.Clear();
        StoredSenders.AddRange(addedSenders);
        addedSenders.Clear();
        StoredErasures.AddRange(addedErasures);
        addedErasures.Clear();
        StoredRecipients.RemoveAll(recipient => removedRecipients.Contains(recipient.Id));
        removedRecipients.Clear();
        StoredSenders.RemoveAll(sender => removedSenders.Contains(sender.Id));
        removedSenders.Clear();
        Published.AddRange(queued);
        queued.Clear();
        Commits++;
        onCommit?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Runs the action as every <see cref="CommitAsync"/> completes, once it has stored and sent.</summary>
    public void OnCommit(Action action) => onCommit = action;

    /// <summary>The next <see cref="CommitAsync"/> throws the failure and stores and sends nothing.</summary>
    public void FailNextCommit(Exception failure) => failNextCommit = failure;

    /// <summary>The next <see cref="FindAsync"/> throws the failure; <see cref="LoadAsync"/> is not affected.</summary>
    public void FailNextFind(Exception failure) => failNextFind = failure;

    /// <summary>
    /// The next <see cref="TryCommitAsync"/> loses a race, as a version that moved on unless <paramref name="how"/>
    /// says otherwise, and stores and sends nothing.
    /// </summary>
    public void LoseNextCommit(LostRace? how = null)
    {
        loseNextCommit = true;
        this.how = how ?? new VersionMovedOn();
    }

    public async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        if (loseNextCommit)
        {
            loseNextCommit = false;
            Discard();
            return how;
        }

        await CommitAsync(cancellationToken);
        return Unit.Value;
    }

    /// <summary>Discards what the command added or queued, as the rolled-back transaction does, and counts the rollback.</summary>
    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        Discard();
        Rollbacks++;
        return Task.CompletedTask;
    }

    private Pharmacy? Lookup(PharmacyIdentifier id) => Stored.SingleOrDefault(pharmacy => pharmacy.Id == id);

    private void Discard()
    {
        added.Clear();
        addedRecipients.Clear();
        addedSenders.Clear();
        addedErasures.Clear();
        removedRecipients.Clear();
        removedSenders.Clear();
        queued.Clear();
    }

    private Erasure? LookupErasure(ErasureIdentifier id) => StoredErasures.SingleOrDefault(erasure => erasure.Id == id);

    private static PagedResult<TItem> PageOf<TItem>(
        List<TItem> all,
        Page page,
        PageSize pageSize)
    {
        List<TItem> items = [.. all.Skip(page.Skip(pageSize)).Take(pageSize.Value)];
        return new PagedResult<TItem>(items, all.Count, page.Value, pageSize.Value);
    }

    private IEnumerable<Membership> MembershipsOf(
        PharmacyIdentifier pharmacy,
        MembershipStatus status) =>
        Stored.Where(stored => stored.Id == pharmacy).SelectMany(stored => stored.Memberships).Where(membership => membership.Status == status);
}
