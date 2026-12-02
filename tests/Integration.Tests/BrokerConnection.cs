using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The tests' own clients of the emulator the application runs on (<see cref="Broker"/>): one to send and receive, and one
/// to manage the emulator, which the tests may do and the services never do (docs/adr/0053). Every test shares both, so
/// disposing a connection closes neither; a channel removes its own subscriptions and receivers.
/// </summary>
public sealed class BrokerConnection : IAsyncDisposable
{
    internal BrokerConnection(
        ServiceBusClient client,
        ServiceBusAdministrationClient administration)
    {
        Client = client;
        Administration = administration;
    }

    public ServiceBusClient Client { get; }

    public ServiceBusAdministrationClient Administration { get; }

    /// <summary>A channel of the test's own, whose subscriptions are removed with it.</summary>
    public Task<BrokerChannel> CreateChannelAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new BrokerChannel(this));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
