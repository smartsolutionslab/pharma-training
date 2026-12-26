using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// The unit of work of an event-sourced module on Marten. An integration event commits in one transaction with what it
/// announces, through Wolverine's outbox, which sends it once that transaction commits: with the events the module's
/// aggregate stores staged, in the event store's (IntegrateWithWolverine), or, where none are staged, with what the module
/// recorded through its DbContext, in that context's own, as in a module without an event store. A transaction the use case
/// opened on the context, such as one holding an advisory lock, is committed with it.
/// <para>
/// Staged events and the DbContext's rows are two transactions, the events first (docs/adr/0012), so a commit of both that
/// also publishes is refused: its announcement could be sent without the rows.
/// </para>
/// </summary>
public abstract class MartenUnitOfWork<TContext>(
    TContext context,
    IAggregateStore aggregates,
    IntegrationEventMetadata metadata,
    IWolverineRuntime runtime) : IUnitOfWork
    where TContext : DbContext
{
    private readonly List<IntegrationEvent> queued = [];

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        Ensure.That(integrationEvent).IsNotNull();
        queued.Add(metadata.Fill(integrationEvent));
        return Task.CompletedTask;
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        var events = aggregates as IMartenAggregateStore
            ?? throw new InvalidOperationException($"{aggregates.GetType().Name} is not a Marten aggregate store; {GetType().Name} commits only what one staged.");
        // Every adapter over the module's store that the scope created stages in one log, in the order of its saves.
        if (!events.HasStagedEvents && queued.Count > 0)
        {
            await CommitWithAnnouncementsAsync(cancellationToken);
            return;
        }

        if (events.HasStagedEvents)
        {
            if (queued.Count > 0 && (context.ChangeTracker.HasChanges() || context.Database.CurrentTransaction is not null))
            {
                throw new InvalidOperationException(
                    $"{GetType().Name} cannot commit aggregate events, the DbContext's changes and integration events in one transaction; publish in a commit of the events or of the changes alone.");
            }

            await CommitStagedEventsAsync(events, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        if (context.Database.CurrentTransaction is not null)
        {
            await context.Database.CommitTransactionAsync(cancellationToken);
        }
    }

    private async Task CommitStagedEventsAsync(
        IMartenAggregateStore events,
        CancellationToken cancellationToken)
    {
        // A message context of this attempt's own, as Wolverine's EF Core outbox has: what a failed attempt published
        // is dropped with it, so a retry does not store the failed attempt's messages a second time.
        var messages = queued.Count > 0 ? new MessageContext(runtime) : null;
        await using (var session = messages is null ? events.OpenSession() : events.OpenSession(messages))
        {
            events.AppendStagedEvents(session);
            if (messages is not null)
            {
                foreach (var integrationEvent in queued)
                {
                    await messages.PublishAsync(integrationEvent);
                }
            }

            await session.SaveChangesAsync(cancellationToken);
        }

        // Only once the transaction committed: a failed commit keeps both, so a retry commits them together.
        events.ClearStagedEvents();
        queued.Clear();
    }

    /// <summary>Commits the DbContext's changes and the integration events in the context's one transaction.</summary>
    private async Task CommitWithAnnouncementsAsync(CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
        }

        // Saved before anything is published, so a save that fails leaves no envelope in the transaction.
        await context.SaveChangesAsync(cancellationToken);
        var outbox = new DbContextOutbox<TContext>(runtime, context, []);
        foreach (var integrationEvent in queued)
        {
            await outbox.PublishAsync(integrationEvent);
        }

        await context.Database.CommitTransactionAsync(cancellationToken);

        // Before the flush: what it fails to send is stored, and Wolverine's durability agent sends it.
        queued.Clear();
        await outbox.FlushOutgoingMessagesAsync();
    }
}
