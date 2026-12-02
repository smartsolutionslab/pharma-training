using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>A unit of work whose commit fails, as a database that went away after the consumer had copied the document.</summary>
internal sealed class FailingCatalogUnitOfWork : ICatalogUnitOfWork
{
    public Task PublishAsync(IntegrationEvent integrationEvent) => Task.CompletedTask;

    public Task CommitAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The database went away.");
}
