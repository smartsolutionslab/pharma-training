using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>Assessment's local copy of the published test definitions in memory, and its unit of work: what is added is stored only once committed.</summary>
internal sealed class InMemoryTestDefinitionCopies : ITestDefinitionCopies, IAssessmentUnitOfWork
{
    private readonly List<TestDefinitionCopy> added = [];

    public List<TestDefinitionCopy> Definitions { get; } = [];

    public int Commits { get; private set; }

    /// <summary>The integration events published through the unit of work, in order.</summary>
    public List<IntegrationEvent> Published { get; } = [];

    public Task<bool> ExistsAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken) =>
        Task.FromResult(Definitions.Any(stored => stored.CourseVersionId == version));

    /// <summary>The stored copy of the version, as the store reads it back: questions and options in position order.</summary>
    public Task<TestDefinitionCopy?> FindAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken)
    {
        var stored = Definitions.SingleOrDefault(candidate => candidate.CourseVersionId == version);
        if (stored is null) return Task.FromResult<TestDefinitionCopy?>(null);

        foreach (var question in stored.Questions)
        {
            question.Options = [.. question.Options.OrderBy(option => option.Position.Value)];
        }

        stored.Questions = [.. stored.Questions.OrderBy(question => question.Position.Value)];
        return Task.FromResult<TestDefinitionCopy?>(stored);
    }

    public void Add(TestDefinitionCopy definition) => added.Add(definition);

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Definitions.AddRange(added);
        added.Clear();
        Commits++;
        return Task.CompletedTask;
    }
}
