using System.Collections.Concurrent;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the fixture keeps of every service host's log for the whole run (#590): each service's last line with the time it
/// was seen, and each envelope its receive log names as delivered from Service Bus. An inbox wait that times out reads
/// both, to tell a late delivery from a lost one. Watched from before the start, so nothing a host logs is missed.
/// </summary>
public sealed class ServiceLogs : IAsyncDisposable
{
    /// <summary>What a host's receive log line starts with, before the envelope id (<c>ReceivedEnvelopeLog.Prefix</c> in <c>src/Host</c>, which this project does not compile).</summary>
    public const string ReceiptPrefix = "Service Bus delivered envelope ";

    private readonly ConcurrentDictionary<string, LastLine> last = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<(string Service, Guid EnvelopeId), Receipt> receipts = new();

    private Task watching = Task.CompletedTask;

    private ServiceLogs()
    {
    }

    /// <summary>Starts watching every service's resource log; call it after the app is built and before it starts.</summary>
    public static ServiceLogs Watch(DistributedApplication app, IReadOnlyList<string> services, CancellationToken stop)
    {
        Ensure.That(app).IsNotNull();
        Ensure.That(services).IsNotNull();

        var logs = app.Services.GetRequiredService<ResourceLoggerService>();
        var model = app.Services.GetRequiredService<DistributedApplicationModel>();
        var watched = new ServiceLogs();
        watched.watching = Task.WhenAll(services.Select(service => watched.WatchAsync(logs, model.Resources.Single(resource => resource.Name == service), stop)));
        return watched;
    }

    /// <summary>The receipt of the envelope in the service's log, or <c>null</c> where it never logged one.</summary>
    public Receipt? ReceiptOf(string service, Guid envelopeId) => receipts.GetValueOrDefault((service, envelopeId));

    /// <summary>The last line the service logged, or <c>null</c> where it has logged nothing this run.</summary>
    public LastLine? LastLineOf(string service) => last.GetValueOrDefault(service);

    public async ValueTask DisposeAsync() => await watching;

    private Task WatchAsync(ResourceLoggerService logs, IResource resource, CancellationToken stop) => Task.Run(
        async () =>
        {
            try
            {
                await foreach (var batch in logs.WatchAsync(resource).WithCancellation(stop))
                {
                    var seen = TimeProvider.System.GetUtcNow();
                    foreach (var line in batch)
                    {
                        Record(resource.Name, line.Content, seen);
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The run is over.
            }
        },
        CancellationToken.None);

    private void Record(string service, string content, DateTimeOffset seen)
    {
        last[service] = new LastLine(content, seen);
        var at = content.IndexOf(ReceiptPrefix, StringComparison.Ordinal);
        if (at < 0)
        {
            return;
        }

        var start = at + ReceiptPrefix.Length;
        var length = Math.Min(36, content.Length - start);
        if (!Guid.TryParse(content.AsSpan(start, length), out var id))
        {
            return;
        }

        receipts.AddOrUpdate(
            (service, id),
            _ => new Receipt(seen, content, 1),
            (_, earlier) => earlier with { Line = content, Times = earlier.Times + 1 });
    }
}
