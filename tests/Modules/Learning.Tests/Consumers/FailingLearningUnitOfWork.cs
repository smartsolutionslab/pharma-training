using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;

/// <summary>A unit of work whose commit fails, as a database that went away after the consumer had copied the document.</summary>
internal sealed class FailingLearningUnitOfWork : ILearningUnitOfWork
{
    public Task PublishAsync(IntegrationEvent integrationEvent) => Task.CompletedTask;

    public Task CommitAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The database went away.");
}
