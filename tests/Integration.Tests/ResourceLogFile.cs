using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Writes one resource's log lines to a file as they come, for the whole run (#596, the emulator's side of a trace). It
/// follows the resource's instances as <see cref="ServiceLogs"/> does, since a resource's lines are kept under the name its
/// instance runs as.
/// </summary>
public sealed class ResourceLogFile : IAsyncDisposable
{
    private readonly StreamWriter writer;

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly Dictionary<string, Task> instances = [with(StringComparer.Ordinal)];

    private Task following = Task.CompletedTask;

    private ResourceLogFile(StreamWriter writer)
    {
        this.writer = writer;
    }

    /// <summary>Starts writing the resource's log to <paramref name="path"/>; call it after the app is built and before it starts.</summary>
    public static ResourceLogFile Write(
        DistributedApplication app,
        string resource,
        string path,
        CancellationToken stop)
    {
        Ensure.That(app).IsNotNull();
        Ensure.That(resource).IsNotNullOrWhiteSpace();
        Ensure.That(path).IsNotNullOrWhiteSpace();

        var file = new ResourceLogFile(new StreamWriter(path, append: false) { AutoFlush = true });
        var logs = app.Services.GetRequiredService<ResourceLoggerService>();
        file.following = file.FollowAsync(app.ResourceNotifications, logs, resource, stop);
        return file;
    }

    public async ValueTask DisposeAsync()
    {
        await following;
        List<Task> watching;
        lock (instances)
        {
            watching = [.. instances.Values];
        }

        await Task.WhenAll(watching);
        await writer.DisposeAsync();
        gate.Dispose();
    }

    private Task FollowAsync(
        ResourceNotificationService notifications,
        ResourceLoggerService logs,
        string resource,
        CancellationToken stop) => Task.Run(
        async () =>
        {
            try
            {
                await foreach (var change in notifications.WatchAsync(stop))
                {
                    if (!string.Equals(change.Resource.Name, resource, StringComparison.Ordinal)) continue;

                    lock (instances)
                    {
                        if (!instances.ContainsKey(change.ResourceId))
                        {
                            instances[change.ResourceId] = WatchAsync(logs, change.ResourceId, stop);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The run is over.
            }
        },
        CancellationToken.None);

    private Task WatchAsync(
        ResourceLoggerService logs,
        string instance,
        CancellationToken stop) => Task.Run(
        async () =>
        {
            try
            {
                await foreach (var batch in logs.WatchAsync(instance).WithCancellation(stop))
                {
                    await gate.WaitAsync(stop);
                    try
                    {
                        foreach (var line in batch)
                        {
                            await writer.WriteLineAsync(line.Content);
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The run is over.
            }
        },
        CancellationToken.None);
}
