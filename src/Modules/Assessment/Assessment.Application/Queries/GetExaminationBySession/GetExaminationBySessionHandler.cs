using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationBySession;

/// <summary>
/// Loads the examination of the learning session by the id derived from it (ADR 0012), read only, with the version's
/// copy if it has arrived. Another person's examination, and an unknown session are not found.
/// </summary>
public sealed class GetExaminationBySessionHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies)
    : IQueryHandler<GetExaminationBySession, Result<AssessmentExaminationDto>>
{
    public async Task<Result<AssessmentExaminationDto>> HandleAsync(
        GetExaminationBySession query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var id = ExaminationIdentifier.For(query.SessionId);
        var loaded = await store.LoadAsync<Examination>(id, cancellationToken);
        if (loaded is not { } examination || examination.Learner != query.Learner)
        {
            return ExaminationFailures.NotFound(id);
        }

        var copy = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        return examination.ToAssessmentExaminationDto(copy);
    }
}
