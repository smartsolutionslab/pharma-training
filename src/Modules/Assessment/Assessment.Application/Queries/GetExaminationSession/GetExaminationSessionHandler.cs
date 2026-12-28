using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationSession;

/// <summary>Loads the examination read only and answers its learning session; an unknown one and another person's are not found.</summary>
public sealed class GetExaminationSessionHandler(IAssessmentAggregateStore store)
    : IQueryHandler<GetExaminationSession, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(
        GetExaminationSession query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.ExaminationId == Guid.Empty) return ExaminationFailures.NotFound(query.ExaminationId);

        var loaded = await store.LoadAsync<Examination>(ExaminationIdentifier.From(query.ExaminationId), cancellationToken);
        if (loaded is not { } examination || examination.Learner.Value != query.Learner)
        {
            return ExaminationFailures.NotFound(query.ExaminationId);
        }

        return examination.Session.Value;
    }
}
