using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using Microsoft.EntityFrameworkCore;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// The unit of work of an event-sourced module on Marten. The events its aggregate stores staged and the integration
/// events it published commit in one transaction of the module's event store, through Wolverine's outbox
/// (IntegrateWithWolverine), which sends them once that transaction commits. What the module recorded through its DbContext (a
/// table its queries read) is saved after them, and a transaction the use case opened on it, such as one holding an advisory
/// lock, is committed with it.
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
        if (events.HasStagedEvents || queued.Count > 0)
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

        await context.SaveChangesAsync(cancellationToken);
        if (context.Database.CurrentTransaction is not null)
        {
            await context.Database.CommitTransactionAsync(cancellationToken);
        }
    }
}
