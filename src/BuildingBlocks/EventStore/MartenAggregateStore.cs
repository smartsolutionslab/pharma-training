using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using Marten;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// A module's aggregate store over its Marten event store (<typeparamref name="TStore"/>): one stream per aggregate, in
/// the module's schema. A save only stages the aggregate's events; the module's unit of work commits them, together with
/// the integration events published beside them.
/// </summary>
public abstract class MartenAggregateStore<TStore>(TStore store) : IAggregateStore, IMartenAggregateStore
    where TStore : class, IDocumentStore
{
    // Set by the module's event store registration when the container creates the store; no other log exists, so a store
    // created another way fails its first save instead of staging where no unit of work commits.
    private MartenStagedEvents? staged;

    // Set there too: the host integrates the store with Wolverine's outbox, which a module's own registrations lack.
    private Func<MessageContext, IDocumentSession>? outboxed;

    public bool HasStagedEvents => staged?.HasEvents ?? false;

    public void StageIn(MartenStagedEvents scope)
    {
        Ensure.That(scope).IsNotNull();

        staged = scope;
    }

    public async Task<Option<TAggregate>> LoadAsync<TAggregate>(
        IAggregateId id,
        CancellationToken cancellationToken)
        where TAggregate : class, IEventSourced
    {
        Ensure.That(id).IsNotNull();

        await using var session = store.QuerySession();
        var events = await session.Events.FetchStreamAsync(id.Value, token: cancellationToken);
        if (events.Count == 0) return Option<TAggregate>.None;

        // Aggregates keep their parameterless constructor private: only loading may create an empty one.
        var aggregate = Activator.CreateInstance(typeof(TAggregate), nonPublic: true) as TAggregate
            ?? throw new InvalidOperationException($"{typeof(TAggregate)} has no parameterless constructor to load it with.");
        aggregate.Replay(events.Select(stored => (IDomainEvent)stored.Data));
        return Option<TAggregate>.Some(aggregate);
    }

    /// <summary>Stages the aggregate's pending events; nothing is stored until the module's unit of work commits.</summary>
    public Task SaveAsync(
        IEventSourced aggregate,
        CancellationToken cancellationToken)
    {
        Ensure.That(aggregate).IsNotNull();

        object[] events = [.. aggregate.PendingEvents];
        if (events.Length == 0) return Task.CompletedTask;

        var log = staged ?? throw new InvalidOperationException(
            $"{GetType().Name} was not created by the module's event store registration, so no unit of work would commit what it stages; resolve it from the container.");

        var stream = aggregate.Id.Value;
        if (aggregate.Version == 0)
        {
            log.Stage(session => session.Events.StartStream(stream, events));
        }
        else
        {
            // The version the stream must reach: Marten rejects the commit if another one appended in between. Marten
            // folds the appends to one stream in a session together, so each one's version counts those staged before it.
            var version = aggregate.Version + events.Length;
            log.Stage(session => session.Events.Append(stream, version, events));
        }

        aggregate.MarkStored();
        return Task.CompletedTask;
    }

    public IDocumentSession OpenSession() => store.LightweightSession();

    // Enrolled in Wolverine's outbox (IntegrateWithWolverine): what messages publishes is stored in this session's
    // transaction and sent once it commits.
    public IDocumentSession OpenSession(MessageContext messages)
    {
        Ensure.That(messages).IsNotNull();

        var open = outboxed
            ?? throw new InvalidOperationException($"{GetType().Name} was not created by its module's event store registration, so it has no session of Wolverine's outbox to publish in.");
        return open(messages);
    }

    public void OpenOutboxedSessionsWith(Func<MessageContext, IDocumentSession> open)
    {
        Ensure.That(open).IsNotNull();

        outboxed = open;
    }

    public void AppendStagedEvents(IDocumentSession session) => staged?.AppendTo(session);

    public void ClearStagedEvents() => staged?.Clear();
}
