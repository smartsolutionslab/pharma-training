using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The examinations' views as the inline projection keeps them: each stream of the store folded through the real
/// <c>ExaminationViewProjection</c>, so a view follows every save at once. <see cref="Forget"/> makes an examination's
/// stream older than the projection: its view then sees only the events appended after the call, onto the blank view
/// Marten makes for them, and there is none until one is appended.
/// </summary>
internal sealed class InMemoryExaminationViews(InMemoryAssessmentAggregateStore store) : IExaminationViews
{
    private readonly Dictionary<Guid, int> forgotten = [];

    public Task<Option<ExaminationView>> FindAsync(
        ExaminationId id,
        CancellationToken cancellationToken)
    {
        Ensure.That(id).IsNotNull();

        if (!store.Streams.TryGetValue(id.Value, out var stream)) return Task.FromResult(Option<ExaminationView>.None);

        if (!forgotten.TryGetValue(id.Value, out var before))
        {
            return Task.FromResult(Option<ExaminationView>.Some(ExaminationViews.Project(stream)));
        }

        if (stream.Count == before) return Task.FromResult(Option<ExaminationView>.None);

        var view = ExaminationViews.ProjectOnto(new ExaminationView { Id = id.Value }, stream.Skip(before));
        return Task.FromResult(Option<ExaminationView>.Some(view));
    }

    /// <summary>The examination's events so far were stored before the projection existed.</summary>
    public void Forget(ExaminationId id) => forgotten[id.Value] = store.Streams[id.Value].Count;
}
