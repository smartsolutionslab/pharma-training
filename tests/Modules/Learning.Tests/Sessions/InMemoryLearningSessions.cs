using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// Learning's session streams in memory, and their views as the inline projection keeps them: a view is the stream
/// folded through the projection, so it follows every commit at once, as Marten's inline projection does. It is also the
/// module's unit of work, and commits as the real one does: a save only stages the aggregate's events, and a commit
/// stores them, sends what was published and keeps the enlisted markers
/// (<see cref="InMemoryAnnouncedEvents(InMemoryLearningSessions)"/>), all of it or none. <see cref="Steps"/> records what
/// commits stored, in the order it happened: saves, publishes, markers, and <see cref="Committed"/> for a commit that
/// announced something; the steps of a commit that lost its race or failed are dropped with it.
/// <see cref="LoseNextCommit"/> makes the next commit lose a race on a stream, as it does when another append landed
/// since the session was loaded, or as a deadlock when given one: <see cref="TryCommitAsync"/> answers how it lost, and
/// <see cref="CommitAsync"/> throws, as Marten's expected-version check does. <see cref="FailNextCommit"/> makes it fail
/// as the database does under it (#679), with <see cref="DatabaseUnavailable"/>.
/// </summary>
internal sealed class InMemoryLearningSessions : ILearningAggregateStore, ILearningSessions, ILearningUnitOfWork
{
    public const string Saved = "save";
    public const string Queued = "publish";
    public const string Committed = "commit";

    private readonly Dictionary<Guid, List<IDomainEvent>> streams = [];
    private readonly List<StagedAppend> staged = [];
    private readonly List<IntegrationEvent> queued = [];
    private readonly List<AppendedEvent> appended = [];
    private readonly List<InMemoryAnnouncedEvents> enlisted = [];
    private int stepsBefore = -1;
    private bool loseNextCommit;
    private bool failNextCommit;

    private LostRace how = LostRaces.VersionMovedOn();
    private CancellationTokenSource? cancelledBeforeNextCommit;

    public IReadOnlyDictionary<Guid, List<IDomainEvent>> Streams => streams;

    /// <summary>Every event the store appended, in the order it appended them: an event's place here, counted from 1, is its sequence in the event store.</summary>
    public IReadOnlyList<AppendedEvent> Appended => appended;

    public int Saves { get; private set; }

    /// <summary>How many times a stream was asked for, found or not.</summary>
    public int Loads { get; private set; }

    public List<IntegrationEvent> Published { get; } = [];

    /// <summary>The commits that announced something; one that only stored a session counts among <see cref="Saves"/> alone.</summary>
    public int Commits { get; private set; }

    public List<string> Steps { get; } = [];

    public Task<Option<TAggregate>> LoadAsync<TAggregate>(
        IAggregateId id,
        CancellationToken cancellationToken)
        where TAggregate : class, IEventSourced
    {
        Loads++;
        if (!streams.TryGetValue(id.Value, out var history)) return Task.FromResult(Option<TAggregate>.None);

        var aggregate = (TAggregate)Activator.CreateInstance(typeof(TAggregate), nonPublic: true)!;
        aggregate.Replay(history);
        return Task.FromResult(Option<TAggregate>.Some(aggregate));
    }

    /// <summary>Stages the aggregate's pending events; the next commit stores them.</summary>
    public Task SaveAsync(
        IEventSourced aggregate,
        CancellationToken cancellationToken)
    {
        Begin();
        staged.Add(new StagedAppend(aggregate.Id.Value, aggregate.Version, [.. aggregate.PendingEvents]));
        aggregate.MarkStored();
        Steps.Add(Saved);
        if (cancelledBeforeNextCommit is { } caller)
        {
            cancelledBeforeNextCommit = null;
            caller.Cancel();
        }

        return Task.CompletedTask;
    }

    /// <summary>Stores what an earlier request or another use case committed to the stream, before the use case under test runs.</summary>
    public async Task StoreAsync(IEventSourced aggregate)
    {
        await SaveAsync(aggregate, CancellationToken.None);
        Append();
    }

    /// <summary>The next commit, whichever way it is made, loses the race on its stream and stores nothing.</summary>
    public void LoseNextCommit(LostRace? how = null)
    {
        loseNextCommit = true;
        this.how = how ?? LostRaces.VersionMovedOn();
    }

    /// <summary>The caller goes away (the request is aborted) once the next save has staged its events, before the commit.</summary>
    public void CancelBeforeNextCommit(CancellationTokenSource caller) => cancelledBeforeNextCommit = caller;

    /// <summary>The next commit fails as the database does under it (#679): it throws <see cref="DatabaseUnavailable"/>, stores and sends nothing.</summary>
    public void FailNextCommit() => failNextCommit = true;

    /// <summary>Commits the markers with every commit of this unit of work, and drops them with a failed one.</summary>
    public void Enlist(InMemoryAnnouncedEvents markers) => enlisted.Add(markers);

    public Task<IReadOnlyList<LearningSessionView>> ListAsync(
        PersonId learner,
        CourseVersionId version,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<LearningSessionView> views = [.. streams.Values
            .Select(LearningSessionViews.Project)
            .Where(view => view.LearnerId == learner.Value && view.CourseVersionId == version.Value)];
        return Task.FromResult(views);
    }

    public Task<Option<LearningSessionView>> FindAsync(
        LearningSessionId id,
        CancellationToken cancellationToken) =>
        Task.FromResult(streams.TryGetValue(id.Value, out var stream)
            ? Option<LearningSessionView>.Some(LearningSessionViews.Project(stream))
            : Option<LearningSessionView>.None);

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        Begin();
        queued.Add(integrationEvent);
        Steps.Add(Queued);
        return Task.CompletedTask;
    }

    /// <summary>What the module's unit of work answers for a commit that may lose a race: how it was lost, with nothing stored or sent.</summary>
    public async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        if (loseNextCommit)
        {
            loseNextCommit = false;
            RollBack();
            return Failure(how);
        }

        await CommitAsync(cancellationToken);
        return Success(Unit.Value);
    }

    /// <summary>Like the module's own commit, a cancelled token commits nothing.</summary>
    public Task CommitAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            RollBack();
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (loseNextCommit)
        {
            loseNextCommit = false;
            RollBack();
            throw new InvalidOperationException("The stream moved on since it was loaded.");
        }

        if (failNextCommit)
        {
            failNextCommit = false;
            RollBack();
            return Task.FromException(new DatabaseUnavailable());
        }

        var onlyStores = staged.Count > 0 && queued.Count == 0;
        Append();
        Published.AddRange(queued);
        queued.Clear();
        foreach (var markers in enlisted)
        {
            markers.Commit();
        }

        if (!onlyStores)
        {
            Commits++;
            Steps.Add(Committed);
        }

        return Task.CompletedTask;
    }

    /// <summary>Remembers where this commit's steps start, to drop them if it stores nothing.</summary>
    private void Begin()
    {
        if (stepsBefore < 0)
        {
            stepsBefore = Steps.Count;
        }
    }

    private void RollBack()
    {
        staged.Clear();
        queued.Clear();
        foreach (var markers in enlisted)
        {
            markers.RollBack();
        }

        if (stepsBefore >= 0)
        {
            Steps.RemoveRange(stepsBefore, Steps.Count - stepsBefore);
            stepsBefore = -1;
        }
    }

    private void Append()
    {
        foreach (var (stream, version, events) in staged)
        {
            var history = streams.GetValueOrDefault(stream) ?? [];
            if (history.Count != version)
            {
                throw new InvalidOperationException($"The stream {stream} moved on since it was loaded.");
            }

            streams[stream] = [.. history, .. events];
            appended.AddRange(events.Select((stored, index) => new AppendedEvent(
                stream,
                history.Count + index + 1L,
                stored)));
            Saves++;
        }

        staged.Clear();
        stepsBefore = -1;
    }

    /// <summary>One save's events, appended to their stream at the version it was loaded at.</summary>
    private sealed record StagedAppend(
        Guid Stream,
        long Version,
        IReadOnlyList<IDomainEvent> Events);
}
