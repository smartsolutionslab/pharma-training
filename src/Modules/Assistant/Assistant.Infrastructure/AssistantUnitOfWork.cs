using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure;

public sealed class AssistantUnitOfWork(IServiceProvider services)
    : ModuleUnitOfWork<AssistantDbContext>(services), IAssistantUnitOfWork;
