using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>
/// The module's event streams in memory, as the event store keeps them: a save only stages the aggregate's pending
/// events, the module's unit of work stores what is staged with its commit, and a load replays a stream into a new
/// aggregate. <see cref="LoseNextCommit"/> makes the next commit lose a race on a stream, as it does when another append
/// landed since the examination was loaded, and store nothing. Each save is recorded in <see cref="Steps"/>, which a unit
/// of work may share to show the order; a commit that lost its race drops the steps since its save.
/// </summary>
internal sealed class InMemoryAssessmentAggregateStore(List<string>? steps = null) : IAssessmentAggregateStore
{
    public const string Saved = "save";

    private readonly Dictionary<Guid, List<IDomainEvent>> streams = [];
    private readonly List<StagedAppend> staged = [];

    private LostRace? losesTo;
    private int stepsBefore;

    public IReadOnlyDictionary<Guid, List<IDomainEvent>> Streams => streams;

    public List<string> Steps { get; } = steps ?? [];

    public int Saves { get; private set; }

    /// <summary>How many times a stream was replayed or asked for, found or not.</summary>
    public int Loads { get; private set; }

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

    /// <summary>Stages the aggregate's pending events; the module's unit of work stores them when it commits.</summary>
    public Task SaveAsync(
        IEventSourced aggregate,
        CancellationToken cancellationToken)
    {
        if (staged.Count == 0)
        {
            stepsBefore = Steps.Count;
        }

        staged.Add(new StagedAppend(aggregate.Id.Value, aggregate.Version, [.. aggregate.PendingEvents]));
        aggregate.MarkStored();
        Steps.Add(Saved);
        return Task.CompletedTask;
    }

    /// <summary>Stores what an earlier request or another use case committed to the stream, before the use case under test runs.</summary>
    public async Task StoreAsync(IEventSourced aggregate)
    {
        await SaveAsync(aggregate, CancellationToken.None);
        CommitStaged();
    }

    /// <summary>The next commit, whichever way it is made, loses the race on its stream and stores nothing.</summary>
    public void LoseNextCommit(LostRace? how = null) => losesTo = how ?? LostRaces.VersionMovedOn();

    /// <summary>For the unit of work: stores what is staged, or answers how the race on a stream was lost, with nothing stored.</summary>
    public Option<LostRace> CommitStaged()
    {
        if (losesTo is { } lost)
        {
            losesTo = null;
            staged.Clear();
            Steps.RemoveRange(stepsBefore, Steps.Count - stepsBefore);
            return Option<LostRace>.Some(lost);
        }

        foreach (var (stream, version, events) in staged)
        {
            var history = streams.GetValueOrDefault(stream) ?? [];
            if (history.Count != version)
            {
                throw new InvalidOperationException($"The stream {stream} moved on since it was loaded.");
            }

            streams[stream] = [.. history, .. events];
            Saves++;
        }

        staged.Clear();
        return Option<LostRace>.None;
    }

    /// <summary>One save's events, appended to their stream at the version it was loaded at.</summary>
    private sealed record StagedAppend(
        Guid Stream,
        long Version,
        IReadOnlyList<IDomainEvent> Events);
}
