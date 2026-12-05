using Azure.Messaging.ServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The subscriptions a test listens on (<see cref="Broker.BindQueueAsync"/>), each a subscription of the test's own to an
/// event's topic, and the receivers that read them. Disposing it removes them, so the emulator keeps no subscription a test
/// made.
/// </summary>
public sealed class BrokerChannel : IAsyncDisposable
{
    private readonly List<(string Topic, string Subscription)> subscriptions = [];

    private readonly Dictionary<string, ServiceBusReceiver> receivers = [with(StringComparer.Ordinal)];

    internal BrokerChannel(BrokerConnection connection) => Connection = connection;

    internal BrokerConnection Connection { get; }

    internal void Owns(
        string topic,
        string subscription) => subscriptions.Add((topic, subscription));

    /// <summary>The receiver of a subscription this channel made, named as <see cref="Broker.BindQueueAsync"/> answers it.</summary>
    internal ServiceBusReceiver ReceiverOf(string queue)
    {
        if (!receivers.TryGetValue(queue, out var receiver))
        {
            var (topic, subscription) = Broker.Split(queue);
            receiver = Connection.Client.CreateReceiver(
                topic,
                subscription,
                new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete });
            receivers.Add(queue, receiver);
        }

        return receiver;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var receiver in receivers.Values)
        {
            await receiver.DisposeAsync();
        }

        foreach (var (topic, subscription) in subscriptions)
        {
            await Connection.Administration.DeleteSubscriptionAsync(topic, subscription);
        }
    }
}
