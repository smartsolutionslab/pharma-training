using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// The erasure log; implemented in its Infrastructure project. What a command adds or changes is saved when it commits
/// the module's unit of work.
/// </summary>
public interface IErasureStore
{
    void Add(Erasure erasure);

    /// <summary>The erasure, for a command: what it changes is saved when the unit of work commits.</summary>
    Task<Erasure?> LoadAsync(
        ErasureIdentifier id,
        CancellationToken cancellationToken);

    /// <summary>The erasure with its steps as it is stored, for a query: nothing that changes it is saved.</summary>
    Task<Erasure?> FindAsync(
        ErasureIdentifier id,
        CancellationToken cancellationToken);

    /// <summary>
    /// The person's erasure whose confirmation is not handled yet, as it is stored. The erasure request answers it, and
    /// accepting an invitation or registering a pharmacy is refused while there is one (#513). Call
    /// <see cref="HoldPersonAsync"/> first.
    /// </summary>
    Task<Erasure?> FindPendingForAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);

    /// <summary>
    /// Begins the unit of work's transaction if none is open and holds the person until it commits or rolls back, so an
    /// erasure request and an acceptance or registration by the same person commit one after the other (#513).
    /// </summary>
    /// <remarks>
    /// A wait past the store's lock timeout ends as a lost race (<see cref="SaveDeadlocked"/>), having held nothing; the
    /// transaction is then broken, so the command rolls it back and answers the retryable 409 (#513's review).
    /// </remarks>
    Task<Result<Unit, LostRace>> HoldPersonAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);

    /// <summary>
    /// Begins the unit of work's transaction if none is open and holds each address, once, in ascending order of its
    /// recipient id, until it commits or rolls back, so an erasure request and an invitation of one of the addresses
    /// commit one after the other (#513). The person is held first, if at all; the requester and the invitation's rows after.
    /// </summary>
    /// <remarks>
    /// A wait past the store's lock timeout ends as a lost race (<see cref="SaveDeadlocked"/>), having held nothing; the
    /// transaction is then broken, so the command rolls it back and answers the retryable 409 (#513's review).
    /// </remarks>
    Task<Result<Unit, LostRace>> HoldAddressesAsync(
        IReadOnlyCollection<EmailAddress> addresses,
        CancellationToken cancellationToken);

    /// <summary>
    /// Whether a person with a pending erasure holds the address on one of their memberships, in any pharmacy, and is or
    /// was a member of the pharmacy: exactly the invitations their erasure request revoked there (#513).
    /// </summary>
    Task<bool> IsPendingForAddressAsync(
        PharmacyIdentifier pharmacy,
        EmailAddress address,
        CancellationToken cancellationToken);

    /// <summary>
    /// Holds the requester until the unit of work commits or rolls back, so their requests count one after the other: one
    /// waits here until the other's erasure is committed and counts it (#514's review). Call it before
    /// <see cref="CountRequestedByAsync"/>.
    /// </summary>
    /// <remarks>
    /// A wait past the store's lock timeout ends as a lost race (<see cref="SaveDeadlocked"/>), having held nothing; the
    /// transaction is then broken, so the command rolls it back and answers the retryable 409 (#513's review).
    /// </remarks>
    Task<Result<Unit, LostRace>> HoldRequesterAsync(
        PersonIdentifier requestedBy,
        CancellationToken cancellationToken);

    /// <summary>How many erasures the actor requested after <paramref name="since"/>, whatever their confirmation.</summary>
    Task<RequestedErasureCount> CountRequestedByAsync(
        PersonIdentifier requestedBy,
        Timestamp since,
        CancellationToken cancellationToken);
}
