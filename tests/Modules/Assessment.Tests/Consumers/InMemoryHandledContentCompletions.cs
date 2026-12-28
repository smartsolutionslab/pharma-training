using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>The content completions Assessment handled, in memory, and its unit of work: a commit stores the streams first and then what was added, as the real one does.</summary>
internal sealed class InMemoryHandledContentCompletions(InMemoryAssessmentAggregateStore examinations) : IHandledContentCompletions, IAssessmentUnitOfWork
{
    private readonly List<HandledContentCompletion> added = [];
    private bool throwOnNextCommit;

    public List<HandledContentCompletion> Handled { get; } = [];

    public int Commits { get; private set; }

    /// <summary>The next commit fails once the streams are stored, as a crash or a lost connection would, and what was added is lost with its scope.</summary>
    public void ThrowOnNextCommit() => throwOnNextCommit = true;

    /// <summary>Removes the identifier's marker, as a marker whose commit failed on every retry.</summary>
    public void Forget(Guid eventIdentifier) => Handled.RemoveAll(row => row.EventIdentifier.Value == eventIdentifier);

    public Task<bool> ContainsAsync(
        IntegrationEventIdentifier eventIdentifier,
        CancellationToken cancellationToken) =>
        Task.FromResult(Handled.Any(handled => handled.EventIdentifier == eventIdentifier));

    public void Add(HandledContentCompletion completion) => added.Add(completion);

    public Task PublishAsync(IntegrationEvent integrationEvent) => Task.CompletedTask;

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        examinations.CommitStaged();
        if (throwOnNextCommit)
        {
            throwOnNextCommit = false;
            added.Clear();
            throw new InvalidOperationException("The commit failed.");
        }

        Handled.AddRange(added);
        added.Clear();
        Commits++;
        return Task.CompletedTask;
    }
}
