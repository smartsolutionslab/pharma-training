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
    Task<Option<Erasure>> LoadAsync(ErasureId id, CancellationToken cancellationToken);

    /// <summary>The erasure with its steps as it is stored, for a query: nothing that changes it is saved.</summary>
    Task<Option<Erasure>> FindAsync(ErasureId id, CancellationToken cancellationToken);

    /// <summary>The person's erasure whose confirmation is not handled yet, as it is stored; #513 reuses it.</summary>
    Task<Option<Erasure>> FindPendingForAsync(PersonId person, CancellationToken cancellationToken);

    /// <summary>
    /// Holds the requester until the unit of work commits or rolls back, so their requests count one after the other: one
    /// waits here until the other's erasure is committed and counts it (#514's review). Call it before
    /// <see cref="CountRequestedByAsync"/>.
    /// </summary>
    Task HoldRequesterAsync(PersonId requestedBy, CancellationToken cancellationToken);

    /// <summary>How many erasures the actor requested after <paramref name="since"/>, whatever their confirmation.</summary>
    Task<int> CountRequestedByAsync(PersonId requestedBy, Timestamp since, CancellationToken cancellationToken);
}
