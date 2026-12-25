using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>The Assessment module's unit of work; implemented in its Infrastructure project.</summary>
public interface IAssessmentUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Commits like <see cref="IUnitOfWork.CommitAsync"/>, but answers how it lost a race (<see cref="LostRace"/>), having
    /// stored and sent nothing: another append landed on a stream since its aggregate was loaded, or PostgreSQL ended the
    /// commit as a deadlock or a serialization failure (docs/adr/0016). A unit of work that cannot lose a race keeps this
    /// one.
    /// </summary>
    async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        await CommitAsync(cancellationToken);
        return Success(Unit.Value);
    }
}
