using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetStartedAttempt;

/// <summary>
/// Answers the started attempt from the examination's view, which the inline projection commits with the start's
/// events, so it holds the attempt even when a submit has closed it since (ADR 0064). A view that saw the examination
/// open saw every attempt, so what it lacks does not exist. An examination whose stream is older than the projection
/// has no view, or a blank one that never saw it open; it is answered from one replay of the stream instead.
/// </summary>
public sealed class GetStartedAttemptHandler(
    IExaminationViews views,
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies)
    : IQueryHandler<GetStartedAttempt, Result<AssessmentStartedAttemptDto, ApiError>>
{
    public async Task<Result<AssessmentStartedAttemptDto, ApiError>> HandleAsync(
        GetStartedAttempt query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.ExaminationId == Guid.Empty || query.AttemptId == Guid.Empty)
        {
            return Failure(ExaminationFailures.NotFound(query.ExaminationId));
        }

        var id = ExaminationId.From(query.ExaminationId);
        var found = await views.FindAsync(id, cancellationToken);
        if (found.HasValue && found.Value.Opened)
        {
            var view = found.Value;
            var viewed = view.Attempts.Find(candidate => candidate.Id == query.AttemptId);
            if (view.LearnerId != query.Learner || viewed is null)
            {
                return Failure(ExaminationFailures.NotFound(query.ExaminationId));
            }

            var copy = await CopyAsync(id, CourseVersionId.From(view.CourseVersionId), cancellationToken);
            return Success(view.ToAssessmentStartedAttemptDto(viewed, copy));
        }

        var loaded = await store.LoadAsync<Examination>(id, cancellationToken);
        if (!loaded.HasValue || loaded.Value.Learner.Value != query.Learner)
        {
            return Failure(ExaminationFailures.NotFound(query.ExaminationId));
        }

        var examination = loaded.Value;
        var attempt = examination.Attempts.FirstOrDefault(candidate => candidate.Id.Value == query.AttemptId);
        if (attempt is null) return Failure(ExaminationFailures.NotFound(query.ExaminationId));

        var replayedCopy = await CopyAsync(id, examination.CourseVersion, cancellationToken);
        return Success(examination.ToAssessmentStartedAttemptDto(attempt, replayedCopy));
    }

    private async Task<TestDefinitionCopy> CopyAsync(
        ExaminationId examination,
        CourseVersionId version,
        CancellationToken cancellationToken)
    {
        var copy = await copies.FindAsync(version, cancellationToken);
        if (!copy.HasValue)
        {
            throw new InvalidOperationException($"The test definition of course version {version} is gone, although examination {examination} started an attempt on it.");
        }

        return copy.Value;
    }
}
