using System.Text.Json;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The tests' way into the application's messaging, the Service Bus emulator (docs/adr/0053): listen to what a service
/// announces on a subscription of the test's own to the event's topic, or send an event as a publishing service's
/// Wolverine does. An event's topic is its full name in lower case. Topics come from the AppHost; the test makes and
/// removes only its own subscriptions, through the emulator's management endpoint, which no service is given.
/// </summary>
public static class Broker
{
    private const string Messaging = "messaging";

    private const string ManagementEndpoint = "emulatorhealth";

    /// <summary>
    /// How long a test waits for a delivery through Service Bus to arrive. The emulator can hold a message for about one
    /// lock period, the subscriptions' default of a minute, before it delivers it: in run 46941825430 an envelope reached
    /// Compliance's and Catalog's subscriptions at the same moment, 60 s after it was sent, with nothing delivered on that
    /// topic in between (#581). The 30 s the tests had under RabbitMQ is shorter than that.
    /// The mechanism, found on #596: with prefetch 0, a message the emulator sent onto the credit a partial batch left open
    /// arrived while no receive call waited and was released; the emulator held some of those for their lock before it
    /// delivered them again. The listeners now prefetch one batch, so that no longer happens. <c>ServiceBusReceiveLinkTests</c>
    /// pins how the emulator treats a release and a lapsed lock. 90 s still covers one lock period plus the redelivery,
    /// which a message cut off by a stopping or pausing listener needs on any broker (#598).
    /// </summary>
    public static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan WaitTimeout = DeliveryTimeout;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private static readonly SemaphoreSlim Opening = new(1, 1);

    private static (string ConnectionString, ServiceBusClient Client, ServiceBusAdministrationClient Administration)? shared;

    /// <summary>
    /// Clients of the test's own to the emulator the application runs on. Every test shares one client, one AMQP connection:
    /// the emulator holds a few connections per namespace, and the services take most of them, so a connection per test
    /// running in parallel would exceed its quota (<c>ConnectionsQuotaExceeded</c>).
    /// </summary>
    public static async Task<BrokerConnection> ConnectAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        Ensure.That(aspire).IsNotNull();

        var connectionString = await aspire.App.GetConnectionStringAsync(Messaging, cancellationToken)
            ?? throw new InvalidOperationException("Messaging has no connection string.");
        await Opening.WaitAsync(cancellationToken);
        try
        {
            if (shared is not { } current || !string.Equals(
                current.ConnectionString,
                connectionString,
                StringComparison.Ordinal))
            {
                var management = aspire.App.GetEndpoint(Messaging, ManagementEndpoint);
                var administration = new ServiceBusAdministrationClient(ServiceBusEmulator.ConnectionString($"sb://{management.Host}:{management.Port}"));
                current = (connectionString, new ServiceBusClient(connectionString), administration);
                shared = current;
            }

            return new BrokerConnection(current.Client, current.Administration);
        }
        finally
        {
            Opening.Release();
        }
    }

    /// <summary>Waits until the event's topic exists. The AppHost declares every topic, so it normally exists at once.</summary>
    public static async Task WaitForExchangeAsync(
        BrokerConnection connection,
        string exchange,
        CancellationToken cancellationToken)
    {
        Ensure.That(connection).IsNotNull();

        var topic = Topic(exchange);
        var started = TimeProvider.System.GetTimestamp();
        while (!(await connection.Administration.TopicExistsAsync(topic, cancellationToken)).Value)
        {
            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"The topic {topic} did not exist after {WaitTimeout.TotalSeconds} s.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>A subscription of the test's own to the event's topic, removed with the channel; answers its name.</summary>
    public static async Task<string> BindQueueAsync(
        BrokerChannel channel,
        string exchange,
        CancellationToken cancellationToken)
    {
        Ensure.That(channel).IsNotNull();

        var topic = Topic(exchange);
        var subscription = $"test-{Guid.CreateVersion7():N}"[..30];
        await channel.Connection.Administration.CreateSubscriptionAsync(
            new CreateSubscriptionOptions(topic, subscription),
            cancellationToken);
        channel.Owns(topic, subscription);
        return $"{topic}/{subscription}";
    }

    /// <summary>The first message on the subscription that is the one wanted; the ones before it are taken off.</summary>
    public static async Task<T> ReceiveAsync<T>(
        BrokerChannel channel,
        string queue,
        Func<T, bool> wanted,
        CancellationToken cancellationToken) =>
        (await ReceiveUntilAsync(channel, queue, wanted, cancellationToken))[^1];

    /// <summary>
    /// Every message on the subscription, in the order it delivers them, up to and including the first that is the last
    /// one wanted. A test that sends a last message after the ones it counts gets every one sent before it.
    /// </summary>
    public static async Task<IReadOnlyList<T>> ReceiveUntilAsync<T>(
        BrokerChannel channel,
        string queue,
        Func<T, bool> last,
        CancellationToken cancellationToken)
    {
        Ensure.That(channel).IsNotNull();
        Ensure.That(last).IsNotNull();

        List<T> received = [];
        var receiver = channel.ReceiverOf(queue);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var delivery = await receiver.ReceiveMessageAsync(PollInterval, cancellationToken);
            if (delivery is null)
            {
                if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
                {
                    throw new TimeoutException($"The wanted message did not reach the subscription within {WaitTimeout.TotalSeconds} s; {received.Count} others did.");
                }

                continue;
            }

            if (!TryParse<T>(delivery, out var message)) continue;

            received.Add(message);
            if (last(message)) return received;
        }
    }

    /// <summary>The next message on the subscription, waiting a moment for one, or nothing.</summary>
    public static async Task<T?> TryReceiveAsync<T>(
        BrokerChannel channel,
        string queue,
        CancellationToken cancellationToken)
        where T : struct
    {
        Ensure.That(channel).IsNotNull();

        var delivery = await channel.ReceiverOf(queue).ReceiveMessageAsync(PollInterval, cancellationToken);
        return delivery is null ? null : JsonSerializer.Deserialize<T>(
            delivery.Body.ToMemory().Span,
            JsonSerializerOptions.Web);
    }

    /// <summary>
    /// The first message on the subscription that is the one wanted, with the <c>MessageId</c> it arrived under; the ones
    /// before it are taken off. Wolverine puts the envelope id there, so a copy on a subscription of the test's own carries
    /// the id that a consuming service's inbox stores for its copy.
    /// </summary>
    public static async Task<(Guid MessageId, JsonElement Body)> ReceiveWithMessageIdAsync(
        BrokerChannel channel,
        string queue,
        Func<JsonElement, bool> wanted,
        CancellationToken cancellationToken)
    {
        Ensure.That(channel).IsNotNull();
        Ensure.That(wanted).IsNotNull();

        var received = 0;
        var receiver = channel.ReceiverOf(queue);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var delivery = await receiver.ReceiveMessageAsync(PollInterval, cancellationToken);
            if (delivery is null)
            {
                if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
                {
                    throw new TimeoutException($"The wanted message did not reach the subscription within {WaitTimeout.TotalSeconds} s; {received} others did.");
                }

                continue;
            }

            received++;
            if (!TryParse(delivery, out var body)) continue;

            if (wanted(body))
            {
                var messageId = delivery.MessageId
                    ?? throw new InvalidOperationException($"The wanted message arrived without a message id: {body.GetRawText()}");
                return (Guid.Parse(messageId), body);
            }
        }
    }

    /// <summary>
    /// The body as JSON, or nothing for one that is not: other tests send malformed bodies through the same topics on
    /// purpose (<see cref="BrokerPublisherIntegrityTests"/>), and a subscription of the test's own receives them too.
    /// </summary>
    private static bool TryParse(
        ServiceBusReceivedMessage delivery,
        out JsonElement body) => TryParse<JsonElement>(delivery, out body);

    /// <summary>The body as a <typeparamref name="T"/>, or nothing for one that is not JSON of that shape.</summary>
    private static bool TryParse<T>(
        ServiceBusReceivedMessage delivery,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? body)
    {
        try
        {
            body = JsonSerializer.Deserialize<T>(delivery.Body.ToMemory().Span, JsonSerializerOptions.Web);
            return body is not null;
        }
        catch (JsonException)
        {
            body = default;
            return false;
        }
    }

    /// <summary>
    /// Sends an event as a publishing service's Wolverine does: to the event's topic, with the type as the message's
    /// <c>Subject</c>, the envelope id as its <c>MessageId</c> and the event as camelCase JSON. The emulator checks no role,
    /// so the test sends for any module.
    /// </summary>
    public static Task SendAsync<T>(
        AspireFixture aspire,
        string type,
        T message,
        Guid messageId,
        CancellationToken cancellationToken) =>
        SendThroughAsync(aspire, type, type, message, messageId, cancellationToken);

    /// <summary>
    /// As <see cref="SendAsync"/>, but through the topic of another event, <paramref name="topicOf"/>: a forged type, which
    /// every consumer's check refuses and Wolverine dead-letters at once in every service subscribed to that topic
    /// (docs/adr/0053).
    /// </summary>
    public static async Task SendThroughAsync<T>(
        AspireFixture aspire,
        string topicOf,
        string type,
        T message,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(aspire, cancellationToken);
        await WaitForExchangeAsync(connection, topicOf, cancellationToken);
        await using var sender = connection.Client.CreateSender(Topic(topicOf));
        var outgoing = new ServiceBusMessage(JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web))
        {
            Subject = type,
            ContentType = "application/json",
            MessageId = messageId.ToString(),
        };

        await sender.SendMessageAsync(outgoing, cancellationToken);
    }

    /// <summary>The topic of an event: its full name in lower case, as the AppHost and Wolverine name it.</summary>
    public static string Topic(string exchange) => exchange.ToLowerInvariant();

    /// <summary>The topic and subscription of a name <see cref="BindQueueAsync"/> answered.</summary>
    internal static (string Topic, string Subscription) Split(string queue)
    {
        var separator = queue.LastIndexOf('/');
        return (queue[..separator], queue[(separator + 1)..]);
    }
}
