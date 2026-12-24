using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>A module's unit of work as Learning and Assessment declare theirs, over <see cref="TestAggregateStore"/>.</summary>
public sealed class TestUnitOfWork(
    TestDbContext context,
    TestAggregateStore aggregates,
    ILogger<TestUnitOfWork> logger)
    : RaceAnsweringMartenUnitOfWork<TestDbContext>(
        context,
        aggregates,
        new IntegrationEventMetadata(TimeProvider.System),
        Substitute.For<IWolverineRuntime>(),
        logger);
