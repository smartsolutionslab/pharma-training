using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;

/// <summary>
/// The Compliance module's unit of work; a commit of it can answer how it lost a race (docs/adr/0002).
/// </summary>
public sealed class ComplianceUnitOfWork(
    IDbContextOutbox<ComplianceDbContext> outbox,
    IntegrationEventMetadata metadata,
    IEnumerable<IDomainEventScraper> scrapers,
    ILogger<ComplianceUnitOfWork> logger)
    : RaceAnsweringUnitOfWork<ComplianceDbContext>(
        outbox,
        metadata,
        scrapers,
        logger),
    IComplianceUnitOfWork;
