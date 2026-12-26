using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure;

public sealed class AssistantUnitOfWork(
    IDbContextOutbox<AssistantDbContext> outbox,
    IntegrationEventMetadata metadata)
    : ModuleUnitOfWork<AssistantDbContext>(
        outbox,
        metadata),
    IAssistantUnitOfWork;
