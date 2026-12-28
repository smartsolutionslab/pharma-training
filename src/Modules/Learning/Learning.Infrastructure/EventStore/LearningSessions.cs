using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using Marten;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

/// <summary>The sessions' views, which <see cref="LearningSessionViewProjection"/> keeps inline with their streams.</summary>
public sealed class LearningSessions(IDocumentStore store) : ILearningSessions
{
    public async Task<IReadOnlyList<ViewedSession>> ListAsync(
        PersonIdentifier learner,
        CourseVersionIdentifier version,
        CancellationToken cancellationToken)
    {
        Ensure.That(learner).IsNotNull();
        Ensure.That(version).IsNotNull();

        await using var session = store.QuerySession();
        var views = await session.Query<LearningSessionView>()
            .Where(view => view.LearnerId == learner.Value && view.CourseVersionId == version.Value)
            .ToListAsync(cancellationToken);
        return [.. views.Select(view => view.ToViewedSession()).OfType<ViewedSession>()];
    }

    public async Task<ViewedSession?> FindAsync(
        LearningSessionIdentifier id,
        CancellationToken cancellationToken)
    {
        Ensure.That(id).IsNotNull();

        await using var session = store.QuerySession();
        var view = await session.LoadAsync<LearningSessionView>(id.Value, cancellationToken);
        return view?.ToViewedSession();
    }
}
