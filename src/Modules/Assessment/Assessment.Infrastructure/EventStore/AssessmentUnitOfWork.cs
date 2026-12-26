using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

public sealed class AssessmentUnitOfWork(
    AssessmentDbContext context,
    IAssessmentAggregateStore aggregates,
    IntegrationEventMetadata metadata,
    IWolverineRuntime runtime,
    ILogger<AssessmentUnitOfWork> logger)
    : RaceAnsweringMartenUnitOfWork<AssessmentDbContext>(
        context,
        aggregates,
        metadata,
        runtime,
        logger),
    IAssessmentUnitOfWork;
