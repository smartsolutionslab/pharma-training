using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Stops a resource of the running application (#647). Aspire's stop command asks ten more times, at jittered intervals,
/// whether the resource has ended, and answers "Failed to stop resource" when it has not: after 13 to 20 seconds. DCP
/// lets a process shut down for 15 seconds before it kills it, so a service that takes nearly that long ends after the
/// command gave up. What counts is therefore whether the resource ended, not what the command answered.
/// </summary>
public static class ResourceStop
{
    /// <summary>How long a resource may still take to end once the stop command has given up, well past DCP's kill.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    extension(DistributedApplication app)
    {
        /// <summary>Stops the resource; throws, naming its last state and the command's answer, when it has not ended within the limit.</summary>
        public async Task StopResourceAsync(
            string resource,
            TimeSpan limit,
            CancellationToken cancellationToken)
        {
            var stopped = await app.ResourceCommands.ExecuteCommandAsync(
                resource,
                KnownResourceCommands.StopCommand,
                cancellationToken);
            if (stopped.Success) return;

            var state = "unknown";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(limit);
            try
            {
                await app.ResourceNotifications.WaitForResourceAsync(
                    resource,
                    change =>
                    {
                        state = change.Snapshot.State?.Text ?? state;
                        return KnownResourceStates.TerminalStates.Contains(state);
                    },
                    timeout.Token);
            }
            catch (OperationCanceledException stalled) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"{resource} did not stop: {limit.TotalSeconds} s after the stop command gave up it is in the state: {state}. The command answered: {stopped.Message}",
                    stalled);
            }
        }
    }
}
