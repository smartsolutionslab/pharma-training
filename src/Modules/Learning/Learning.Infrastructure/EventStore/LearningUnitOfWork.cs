using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

public sealed class LearningUnitOfWork(
    LearningDbContext context,
    ILearningAggregateStore aggregates,
    IntegrationEventMetadata metadata,
    IWolverineRuntime runtime,
    ILogger<LearningUnitOfWork> logger)
    : RaceAnsweringMartenUnitOfWork<LearningDbContext>(
        context,
        aggregates,
        metadata,
        runtime,
        logger),
    ILearningUnitOfWork;
