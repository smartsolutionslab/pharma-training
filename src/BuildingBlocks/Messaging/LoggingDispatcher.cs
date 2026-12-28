using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

/// <summary>
/// Every request sent through <see cref="IDispatcher"/> writes its entry and Activity (<see cref="UseCaseLog"/>) here, once,
/// so a handler logs neither its start nor its end.
/// </summary>
public sealed class LoggingDispatcher(
    Dispatcher dispatcher,
    ILogger<Dispatcher> logger,
    TimeProvider time) : IDispatcher
{
    public Task<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return UseCaseLog.RunAsync(
            logger,
            time,
            UseCaseKind.Command,
            command.GetType(),
            () => dispatcher.SendAsync(
                command,
                cancellationToken),
            cancellationToken);
    }

    public Task<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return UseCaseLog.RunAsync(
            logger,
            time,
            UseCaseKind.Query,
            query.GetType(),
            () => dispatcher.QueryAsync(
                query,
                cancellationToken),
            cancellationToken);
    }
}
