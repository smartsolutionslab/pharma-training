using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetAttemptResult;

/// <summary>
/// A submitted attempt's result of the learner's own examination, loaded read only; another person's examination is
/// not found, like an unknown one, and so is an attempt it does not hold or one still open.
/// </summary>
public sealed class GetAttemptResultHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies)
    : IQueryHandler<GetAttemptResult, Result<AssessmentAttemptResultDto>>
{
    public async Task<Result<AssessmentAttemptResultDto>> HandleAsync(
        GetAttemptResult query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.ExaminationId == Guid.Empty) return ExaminationFailures.NotFound(query.ExaminationId);

        var loaded = await store.LoadAsync<Examination>(ExaminationIdentifier.From(query.ExaminationId), cancellationToken);
        if (loaded is not { } examination || examination.Learner.Value != query.Learner)
        {
            return ExaminationFailures.NotFound(query.ExaminationId);
        }

        var attempt = examination.Attempts.SingleOrDefault(candidate => candidate.Id.Value == query.AttemptId);
        if (attempt is not { State: AttemptClosed closed }) return ExaminationFailures.NotFound(query.ExaminationId);

        var found = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        if (found is not { } copy)
        {
            throw new InvalidOperationException($"The test definition of course version {examination.CourseVersion} is gone, although examination {examination.Id} scored an attempt on it.");
        }

        return examination.ToAssessmentAttemptResultDto(attempt, closed, copy);
    }
}
