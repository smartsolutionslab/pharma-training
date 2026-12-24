using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// The Organisation module's unit of work over its context, the one the request's stores use, whose transaction
/// <see cref="RollbackAsync"/> ends.
/// </summary>
public sealed class OrganisationUnitOfWork(
    IDbContextOutbox<OrganisationDbContext> outbox,
    IntegrationEventMetadata metadata,
    IEnumerable<IDomainEventScraper> scrapers,
    ILogger<OrganisationUnitOfWork> logger,
    OrganisationDbContext context)
    : RaceAnsweringUnitOfWork<OrganisationDbContext>(
        outbox,
        metadata,
        scrapers,
        logger),
    IOrganisationUnitOfWork
{
    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            await context.Database.RollbackTransactionAsync(cancellationToken);
        }
    }
}
