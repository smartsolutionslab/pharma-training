using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// Assessment's unit of work as its outbox behaves: one commit stores what the aggregate store staged, sends what was
/// published and keeps the markers, all of it or none, and a cancelled token commits nothing. Publishes and commits that
/// announce something are recorded in <paramref name="steps"/>, which the aggregate store and the markers share, so a
/// test sees their order; the steps of a commit that lost its race are dropped with it.
/// </summary>
internal sealed class RecordingAssessmentUnitOfWork(
    List<string> steps,
    InMemoryAssessmentAggregateStore? examinations = null,
    InMemoryAnnouncedEvents? markers = null) : IAssessmentUnitOfWork
{
    public const string Queued = "publish";
    public const string Committed = "commit";

    private readonly List<IntegrationEvent> queued = [];

    public List<IntegrationEvent> Published { get; } = [];

    /// <summary>The commits that announced something; one that only stored an examination counts among its saves alone.</summary>
    public int Commits { get; private set; }

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        queued.Add(integrationEvent);
        steps.Add(Queued);
        return Task.CompletedTask;
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        if ((await TryCommitAsync(cancellationToken)).IsFailure)
        {
            throw new InvalidOperationException("The stream moved on since it was loaded.");
        }
    }

    public Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stored = examinations?.Saves;
        var lost = examinations?.CommitStaged() ?? Option<LostRace>.None;
        if (lost.HasValue)
        {
            queued.Clear();
            markers?.RollBack();
            return Task.FromResult<Result<Unit, LostRace>>(Failure(lost.Value));
        }

        var onlyStores = queued.Count == 0 && examinations?.Saves != stored;
        Published.AddRange(queued);
        queued.Clear();
        markers?.Commit();
        if (!onlyStores)
        {
            Commits++;
            steps.Add(Committed);
        }

        return Task.FromResult<Result<Unit, LostRace>>(Success(Unit.Value));
    }
}
