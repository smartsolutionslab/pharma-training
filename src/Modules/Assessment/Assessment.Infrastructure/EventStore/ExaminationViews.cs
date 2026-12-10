using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using Marten;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>The examinations' views, which <see cref="ExaminationViewProjection"/> keeps inline with their streams.</summary>
public sealed class ExaminationViews(IDocumentStore store) : IExaminationViews
{
    public async Task<Option<ExaminationView>> FindAsync(
        ExaminationId id,
        CancellationToken cancellationToken)
    {
        Ensure.That(id).IsNotNull();

        await using var session = store.QuerySession();
        return await session.LoadAsync<ExaminationView>(id.Value, cancellationToken) is { } view
            ? Option<ExaminationView>.Some(view)
            : Option<ExaminationView>.None;
    }
}
