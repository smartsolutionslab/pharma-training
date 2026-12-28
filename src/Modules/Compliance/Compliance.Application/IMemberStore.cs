using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;

/// <summary>
/// Compliance's copies of Organisation's memberships, their changes and their endings; implemented in its Infrastructure
/// project. What is added is saved when the module's unit of work commits. The consumers never change what they stored:
/// a change of job function or role is a row of its own, one per version, and the current state is resolved when it is
/// read (docs/adr/0015). A later erasure (DSGVO) would be a deliberate new path, not a breach of this store.
/// </summary>
public interface IMemberStore
{
    Task<bool> ExistsAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken);

    void Add(Member member);

    Task<bool> IsEndedAsync(
        MembershipIdentifier membership,
        CancellationToken cancellationToken);

    void Add(MembershipEnding ending);

    /// <summary>Whether the change of this membership at this version is stored.</summary>
    Task<bool> HasChangeAsync(
        MembershipIdentifier membership,
        MembershipVersion version,
        CancellationToken cancellationToken);

    void Add(MembershipChange change);

    /// <summary>
    /// Holds each person's memberships in the pharmacy until the unit of work commits or is discarded: one
    /// transaction-scoped advisory lock per person and pharmacy, taken in ascending order of the person's id, each
    /// waited for at most 5 s. Every use case that opens an assignment of a person in a pharmacy, and the consumer that
    /// ends their membership there, calls it before it reads the person's membership, so they run one after the other
    /// (docs/adr/0065). A wait past the bound answers <see cref="SaveDeadlocked"/>; the transaction is failed then, and
    /// the caller saves nothing.
    /// </summary>
    Task<Result<Unit, LostRace>> HoldMembershipsAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken);

    /// <summary>The person's memberships in the pharmacy that have not ended, each as it stands now with its changes.</summary>
    Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsAsync(
        PersonIdentifier person,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken);

    /// <summary>Every membership in the pharmacy that has not ended, each as it stands now with its changes.</summary>
    Task<IReadOnlyList<CurrentMembership>> ActiveMembershipsInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken);

    /// <summary>Which of the persons have a membership in the pharmacy that has not ended.</summary>
    Task<IReadOnlySet<PersonIdentifier>> ActiveMembersAsync(
        PharmacyIdentifier pharmacy,
        IReadOnlyCollection<PersonIdentifier> persons,
        CancellationToken cancellationToken);

    /// <summary>Every member of the person, in every pharmacy and whether ended or not, tracked so a commit saves what is changed.</summary>
    Task<IReadOnlyList<Member>> MembersOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);

    /// <summary>Every change of the person's memberships, tracked so a commit saves what is changed.</summary>
    Task<IReadOnlyList<MembershipChange>> ChangesOfPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);
}
