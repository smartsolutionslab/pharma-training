using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetCurrentAttempt;

/// <summary>The open attempt of the learner's own examination, loaded read only; another person's examination is not found, like an unknown one.</summary>
public sealed class GetCurrentAttemptHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies)
    : IQueryHandler<GetCurrentAttempt, Result<AssessmentAttemptDto>>
{
    public async Task<Result<AssessmentAttemptDto>> HandleAsync(
        GetCurrentAttempt query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.ExaminationId == Guid.Empty) return ExaminationFailures.NotFound(query.ExaminationId);

        var loaded = await store.LoadAsync<Examination>(ExaminationIdentifier.From(query.ExaminationId), cancellationToken);
        if (loaded is not { } examination || examination.Learner.Value != query.Learner)
        {
            return ExaminationFailures.NotFound(query.ExaminationId);
        }

        if (examination.CurrentAttempt is not { } current)
        {
            return ExaminationFailures.From(ExaminationErrors.NoOpenAttempt(examination.Id));
        }

        var found = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        if (found is not { } copy)
        {
            throw new InvalidOperationException($"The test definition of course version {examination.CourseVersion} is gone, although examination {examination.Id} started an attempt on it.");
        }

        return current.ToAssessmentAttemptDto(copy);
    }
}
