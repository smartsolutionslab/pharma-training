using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>An event-sourced module's unit of work, over the tests' context.</summary>
public sealed class EventSourcedUnitOfWork(
    LockContext context,
    IAggregateStore aggregates,
    IWolverineRuntime runtime)
    : MartenUnitOfWork<LockContext>(
        context,
        aggregates,
        new IntegrationEventMetadata(TimeProvider.System),
        runtime);
