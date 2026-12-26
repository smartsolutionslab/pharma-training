using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure;

public sealed class CatalogUnitOfWork(
    IDbContextOutbox<CatalogDbContext> outbox,
    IntegrationEventMetadata metadata)
    : ModuleUnitOfWork<CatalogDbContext>(
        outbox,
        metadata),
    ICatalogUnitOfWork;
