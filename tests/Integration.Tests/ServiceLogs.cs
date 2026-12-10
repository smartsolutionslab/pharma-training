using System.Collections.Concurrent;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the fixture keeps of every service host's log for the whole run (#590): each service's last line with the time it
/// was seen, and each envelope its receive log names as delivered from Service Bus. An inbox wait that times out reads
/// both, to tell a late delivery from a lost one. Watched from before the start, so nothing a host logs is missed. A test
/// may also watch every line a service logs for a while (<see cref="WatchLines"/>).
/// </summary>
public sealed class ServiceLogs : IAsyncDisposable
{
    /// <summary>What a host's receive log line starts with, before the envelope id (<c>ReceivedEnvelopeLog.Prefix</c> in <c>src/Host</c>, which this project does not compile).</summary>
    public const string ReceiptPrefix = "Service Bus delivered envelope ";

    private readonly ConcurrentDictionary<string, LastLine> last = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<(string Service, Guid EnvelopeId), Receipt> receipts = new();

    private readonly ConcurrentDictionary<string, Throttling> throttling = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, Task> instances = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<WatchedLines, byte> watches = new();

    private Task watching = Task.CompletedTask;

    private ServiceLogs()
    {
    }

    /// <summary>Starts watching every service's resource log; call it after the app is built and before it starts.</summary>
    public static ServiceLogs Watch(
        DistributedApplication app,
        IReadOnlyList<string> services,
        CancellationToken stop)
    {
        Ensure.That(app).IsNotNull();
        Ensure.That(services).IsNotNull();

        var logs = app.Services.GetRequiredService<ResourceLoggerService>();
        var watched = new ServiceLogs();
        watched.watching = watched.FollowAsync(
            app.ResourceNotifications,
            logs,
            services.ToHashSet(StringComparer.Ordinal),
            stop);
        return watched;
    }

    /// <summary>An index that watches no app, filled only through <see cref="Record"/>; for testing the index itself.</summary>
    internal static ServiceLogs Unwatched() => new();

    /// <summary>The receipt of the envelope in the service's log, or <c>null</c> where it never logged one.</summary>
    public Receipt? ReceiptOf(
        string service,
        Guid envelopeId) => receipts.GetValueOrDefault((service, envelopeId));

    /// <summary>The last line the service logged, or <c>null</c> where it has logged nothing this run.</summary>
    public LastLine? LastLineOf(string service) => last.GetValueOrDefault(service);

    /// <summary>The service's lines naming Service Bus throttling (error 50002, <c>ServiceBusy</c>), or <c>null</c> where it logged none this run.</summary>
    public Throttling? ThrottlingOf(string service) => throttling.GetValueOrDefault(service);

    /// <summary>
    /// Keeps every line <paramref name="service"/> logs from now on, in order, until the watch is disposed (#678's
    /// review): for a test that looks for what a request of its own made the host log, a warning's header and message
    /// lines included.
    /// </summary>
    public WatchedLines WatchLines(string service)
    {
        Ensure.That(service).IsNotNullOrWhiteSpace();

        var watch = new WatchedLines(service, ended => watches.TryRemove(ended, out _));
        watches[watch] = 0;
        return watch;
    }

    public async ValueTask DisposeAsync()
    {
        await watching;
        await Task.WhenAll(instances.Values);
    }

    /// <summary>
    /// Watches each service's log under the name its instance runs as. A host's lines are kept under that name, with a
    /// suffix the orchestrator gives it as the app starts, not under the model's name: watched by the model's resource
    /// before the start, a log stays empty. The notifications name each instance as soon as it exists, and the log
    /// service replays what an instance logged before it is watched.
    /// </summary>
    private Task FollowAsync(
        ResourceNotificationService notifications,
        ResourceLoggerService logs,
        HashSet<string> services,
        CancellationToken stop) => Task.Run(
        async () =>
        {
            try
            {
                await foreach (var change in notifications.WatchAsync(stop))
                {
                    if (services.Contains(change.Resource.Name) && !instances.ContainsKey(change.ResourceId))
                    {
                        instances[change.ResourceId] = WatchAsync(logs, change.Resource.Name, change.ResourceId, stop);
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
        string service,
        string instance,
        CancellationToken stop) => Task.Run(
        async () =>
        {
            try
            {
                await foreach (var batch in logs.WatchAsync(instance).WithCancellation(stop))
                {
                    var seen = TimeProvider.System.GetUtcNow();
                    foreach (var line in batch)
                    {
                        Record(service, line.Content, seen);
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The run is over.
            }
        },
        CancellationToken.None);

    /// <summary>Indexes one line the service logged, seen at <paramref name="seen"/>.</summary>
    internal void Record(
        string service,
        string content,
        DateTimeOffset seen)
    {
        foreach (var watch in watches.Keys)
        {
            if (string.Equals(watch.Service, service, StringComparison.Ordinal))
            {
                watch.Add(content);
            }
        }

        last[service] = new LastLine(content, seen);
        if (NamesThrottling(content))
        {
            throttling.AddOrUpdate(
                service,
                _ => new Throttling(1, seen, seen),
                (_, earlier) => earlier with { Lines = earlier.Lines + 1, LastSeenAt = seen });
        }

        var at = content.IndexOf(ReceiptPrefix, StringComparison.Ordinal);
        if (at < 0) return;

        var start = at + ReceiptPrefix.Length;
        var length = Math.Min(36, content.Length - start);
        if (!Guid.TryParse(content.AsSpan(start, length), out var id)) return;

        receipts.AddOrUpdate(
            (service, id),
            _ => new Receipt(seen, content, 1),
            (_, earlier) => earlier with { Line = content, Times = earlier.Times + 1 });
    }

    /// <summary>
    /// Whether a line names Service Bus throttling: the emulator's message ("the entity is being throttled", error code
    /// 50002) or the client's reason <c>ServiceBusy</c>. The bare number is not enough; an id may hold it.
    /// </summary>
    private static bool NamesThrottling(string content) =>
        content.Contains("being throttled", StringComparison.OrdinalIgnoreCase)
        || content.Contains("ServiceBusy", StringComparison.Ordinal)
        || content.Contains("Error code : 50002", StringComparison.Ordinal);
}
