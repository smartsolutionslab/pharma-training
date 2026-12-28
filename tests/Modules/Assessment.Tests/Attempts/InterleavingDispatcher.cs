using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.StartAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The real dispatcher, with another request of the learner landing right after a start was stored and before the
/// route reads anything back: <paramref name="afterStart"/> runs once a <see cref="StartAttempt"/> has succeeded, as a
/// parallel request would between the start's command and its reads (#697).
/// </summary>
internal sealed class InterleavingDispatcher(
    IDispatcher inner,
    Func<Task> afterStart) : IDispatcher
{
    public async Task<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken)
    {
        var result = await inner.SendAsync(command, cancellationToken);
        if (command is StartAttempt && result is Result<AttemptIdentifier> started && started is AttemptIdentifier)
        {
            await afterStart();
        }

        return result;
    }

    public Task<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken) =>
        inner.QueryAsync(query, cancellationToken);
}
