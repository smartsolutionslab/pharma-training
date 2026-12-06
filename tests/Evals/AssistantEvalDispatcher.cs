using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CountWords;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The dispatcher the assistant's tools are sent through in the evals: <see cref="CountWords"/> goes to the module's
/// own handler, which needs no database, and every count it returns is kept. Anything else is a tool the evals do not
/// know yet, and fails the run.
/// </summary>
public sealed class AssistantEvalDispatcher : IDispatcher
{
    private readonly List<int> counts = [];

    /// <summary>Every count the tool returned, in the order the agent asked.</summary>
    public IReadOnlyList<int> Counts => counts;

    public Task<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"The assistant's evals send no command, but the agent sent {command?.GetType().Name}.");

    public async Task<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken)
    {
        if (query is not CountWords countWords)
        {
            throw new InvalidOperationException($"The assistant's evals answer CountWords alone, but the agent asked {query?.GetType().Name}.");
        }

        var result = await new CountWordsHandler().HandleAsync(countWords, cancellationToken);
        if (result.IsSuccess)
        {
            counts.Add(result.Value);
        }

        return (TResult)(object)result;
    }
}
