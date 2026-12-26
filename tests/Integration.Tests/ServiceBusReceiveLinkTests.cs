using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #596, experiments E1a–E1c (docs/specs/596-deliveries-after-their-lock-lapses.md, §4.2): how the Service Bus emulator
/// treats a delivery its receiver released, with the AMQP <c>Released</c> outcome, instead of returning it to a caller.
/// They observe third-party behaviour, not ours: each runs on a subscription of its own to Organisation's
/// <c>PharmacyRegisteredV1</c> topic, which no service consumes, so nothing but the test reads what it sends. The
/// subscription asks for a 10 s lock to keep each experiment short, and each times against the lock the emulator reports
/// back (the emulator accepts the 10 s). Each lasts at most that lock plus 20 s. The predictions of E1a and E1b failed on
/// their first run; they now pin what the emulator was seen to do.
/// </summary>
[Trait("Scope", "Platform")]
public class ServiceBusReceiveLinkTests(AspireFixture aspire)
{
    private const string PharmacyRegistered = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.PharmacyRegisteredV1";

    private static readonly TimeSpan RequestedLock = TimeSpan.FromSeconds(10);

    // How long after its lock lapses a released message is still looked for.
    private static readonly TimeSpan BeyondTheLock = TimeSpan.FromSeconds(20);

    // A message back within this was made available again at once, not held for its lock.
    private static readonly TimeSpan AtOnce = TimeSpan.FromSeconds(3);

    // Allowance for the lock having started when the message was transferred, slightly before it is timed.
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan ReceiveWait = TimeSpan.FromSeconds(1);

    // How long E1b and E1c leave the receiver without a receive call after the send.
    private static readonly TimeSpan NoReceiveWaits = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The control the experiments read their delivery counts against: a message received in PeekLock and never settled
    /// comes back once its lock lapses, and the emulator counts that as its second delivery.
    /// </summary>
    [Fact]
    public async Task A_delivery_whose_lock_lapses_comes_back_after_its_lock_as_delivery_2()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var sent = Ids(1);
        var (topic, subscription, lockDuration) = await CreateSubscriptionAsync(connection, sent, cancellationToken);
        try
        {
            await SendAsync(sent, cancellationToken);
            await using var receiver = connection.Client.CreateReceiver(
                topic,
                subscription,
                new ServiceBusReceiverOptions { PrefetchCount = 0, ReceiveMode = ServiceBusReceiveMode.PeekLock });
            var first = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(5), cancellationToken);
            var locked = TimeProvider.System.GetTimestamp();
            first.ShouldNotBeNull("The message sent did not arrive.");
            first.DeliveryCount.ShouldBe(1);

            var arrivals = await ReceiveAsync(receiver, sent, locked, lockDuration + BeyondTheLock, cancellationToken);

            var seen = Describe(arrivals, lockDuration);
            arrivals.ShouldNotBeEmpty($"The message left locked did not come back within the lock plus {BeyondTheLock.TotalSeconds} s.");
            arrivals[0].DeliveryCount.ShouldBe(2, seen);
            arrivals[0].After.ShouldBeGreaterThanOrEqualTo(lockDuration - Slack, seen);
        }
        finally
        {
            await connection.Administration.DeleteSubscriptionAsync(topic, subscription, CancellationToken.None);
        }
    }

    /// <summary>
    /// E1a: a prefetching receiver that closes while it holds cached messages releases them (<c>CloseInternal</c>). H1
    /// predicted that the emulator holds a released message until its lock lapses and counts the delivery; it does
    /// neither. The first run saw both released messages come back 0.0 and 0.1 s after the close, as delivery 1, while
    /// another receiver had got neither of them in the 2 s before it. So the emulator (2.0.1) makes a <c>Released</c>
    /// message available again at once and does not count the delivery: a release costs no lock period there.
    /// </summary>
    [Fact]
    public async Task A_delivery_released_by_its_receiver_comes_back_at_once_on_its_first_delivery()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var sent = Ids(3);
        var (topic, subscription, lockDuration) = await CreateSubscriptionAsync(connection, sent, cancellationToken);
        try
        {
            await SendAsync(sent, cancellationToken);
            long locked;
            string taken;
            await using (var prefetching = connection.Client.CreateReceiver(
                topic,
                subscription,
                new ServiceBusReceiverOptions { PrefetchCount = 5, ReceiveMode = ServiceBusReceiveMode.PeekLock }))
            {
                var first = await prefetching.ReceiveMessagesAsync(1, TimeSpan.FromSeconds(5), cancellationToken);
                locked = TimeProvider.System.GetTimestamp();
                first.Count.ShouldBe(1, "The prefetching receiver returned no message of the three sent.");
                first[0].DeliveryCount.ShouldBe(1);
                taken = first[0].MessageId;
                await prefetching.CompleteMessageAsync(first[0], cancellationToken);

                // The other two are locked in the prefetching receiver's cache: another receiver gets neither of them.
                await using (var probe = connection.Client.CreateReceiver(
                    topic,
                    subscription,
                    new ServiceBusReceiverOptions { PrefetchCount = 0, ReceiveMode = ServiceBusReceiveMode.PeekLock }))
                {
                    var meanwhile = await probe.ReceiveMessagesAsync(20, TimeSpan.FromSeconds(2), cancellationToken);
                    meanwhile.ShouldBeEmpty($"Another receiver got {string.Join(", ", meanwhile.Select(message => $"{message.MessageId} as delivery {message.DeliveryCount}"))} while the prefetching receiver should have held them locked in its cache.");
                }

                await prefetching.CloseAsync(cancellationToken);
            }

            var heldFor = TimeProvider.System.GetElapsedTime(locked);
            var closed = TimeProvider.System.GetTimestamp();
            string[] released = [.. sent.Where(id => id != taken)];
            await using var receiver = connection.Client.CreateReceiver(
                topic,
                subscription,
                new ServiceBusReceiverOptions { PrefetchCount = 0, ReceiveMode = ServiceBusReceiveMode.PeekLock });
            var arrivals = await ReceiveAsync(
                receiver,
                released,
                closed,
                lockDuration + BeyondTheLock,
                cancellationToken);

            var seen = $"{Describe(arrivals, lockDuration)}, timed from the close, {heldFor.TotalSeconds:0.0} s after they were locked";
            arrivals.Count.ShouldBe(
                2,
                $"Of the two messages released on close, only these came back within the lock plus {BeyondTheLock.TotalSeconds} s: {seen}");
            arrivals.ShouldAllBe(
                arrival => arrival.DeliveryCount == 1,
                $"The emulator counted the release as a delivery: {seen}");
            arrivals.ShouldAllBe(
                arrival => arrival.After < AtOnce,
                $"The emulator held the released messages instead of making them available at once: {seen}");
        }
        finally
        {
            await connection.Administration.DeleteSubscriptionAsync(topic, subscription, CancellationToken.None);
        }
    }

    /// <summary>
    /// E1b: a receiver with prefetch 0 leaves the credit of an empty receive out. H1 predicted outcome (iii): the emulator
    /// sends a message onto that credit while no receive call waits, the SDK releases it, and the emulator holds it for
    /// its lock. The first run saw outcome (i) instead: the next receive, 2 s after the send, returned it as delivery 1.
    /// Either the emulator sends nothing onto idle credit, or what it sends and the SDK releases is available again at
    /// once without counting a delivery (E1a); both leave a message sent while no receive waits no later than the next
    /// receive.
    /// </summary>
    [Fact]
    public async Task A_message_sent_while_no_receive_waits_is_returned_by_the_next_receive_on_its_first_delivery()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var sent = Ids(1);
        var (topic, subscription, lockDuration) = await CreateSubscriptionAsync(connection, sent, cancellationToken);
        try
        {
            var arrival = await SendWhileNoReceiveWaitsAsync(
                connection,
                topic,
                subscription,
                sent,
                prefetchCount: 0,
                lockDuration,
                cancellationToken);

            var seen = Describe(arrival, lockDuration);
            arrival.ShouldNotBeEmpty($"The message sent while no receive waited did not come back within the lock plus {BeyondTheLock.TotalSeconds} s.");
            arrival[0].DeliveryCount.ShouldBe(1, $"Not outcome (i): {seen}");
            arrival[0].After.ShouldBeLessThan(
                NoReceiveWaits + AtOnce,
                $"Not outcome (i), the next receive did not return it: {seen}");
        }
        finally
        {
            await connection.Administration.DeleteSubscriptionAsync(topic, subscription, CancellationToken.None);
        }
    }

    /// <summary>
    /// E1c: with a prefetch the link caches a message that arrives while no receive call waits (the SDK's
    /// <c>AutoSendFlow</c> path), so the next receive returns it on its first delivery. The prediction held.
    /// </summary>
    [Fact]
    public async Task A_prefetching_receiver_returns_a_message_sent_while_no_receive_waits_on_its_first_delivery()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var sent = Ids(1);
        var (topic, subscription, lockDuration) = await CreateSubscriptionAsync(connection, sent, cancellationToken);
        try
        {
            var arrival = await SendWhileNoReceiveWaitsAsync(
                connection,
                topic,
                subscription,
                sent,
                prefetchCount: 20,
                lockDuration,
                cancellationToken);

            var seen = Describe(arrival, lockDuration);
            arrival.ShouldNotBeEmpty($"The message sent while no receive waited did not come back within the lock plus {BeyondTheLock.TotalSeconds} s.");
            arrival[0].DeliveryCount.ShouldBe(
                1,
                $"The prefetching receiver did not return it on its first delivery: {seen}");
            arrival[0].After.ShouldBeLessThan(
                NoReceiveWaits + AtOnce,
                $"The prefetching receiver did not return it at once: {seen}");
        }
        finally
        {
            await connection.Administration.DeleteSubscriptionAsync(topic, subscription, CancellationToken.None);
        }
    }

    /// <summary>
    /// E1b and E1c: an empty receive, a message sent, 2 s without a receive call, then receives until it comes back or the
    /// lock plus 20 s have passed, timed from the send.
    /// </summary>
    private async Task<IReadOnlyList<Arrival>> SendWhileNoReceiveWaitsAsync(
        BrokerConnection connection,
        string topic,
        string subscription,
        string[] sent,
        int prefetchCount,
        TimeSpan lockDuration,
        CancellationToken cancellationToken)
    {
        await using var receiver = connection.Client.CreateReceiver(
            topic,
            subscription,
            new ServiceBusReceiverOptions { PrefetchCount = prefetchCount, ReceiveMode = ServiceBusReceiveMode.PeekLock });
        var empty = await receiver.ReceiveMessagesAsync(20, ReceiveWait, cancellationToken);
        empty.ShouldBeEmpty("The test's own subscription held a message before the experiment sent one.");

        await SendAsync(sent, cancellationToken);
        var sentAt = TimeProvider.System.GetTimestamp();
        await Task.Delay(NoReceiveWaits, cancellationToken);

        return await ReceiveAsync(receiver, sent, sentAt, lockDuration + BeyondTheLock, cancellationToken);
    }

    /// <summary>
    /// A subscription of the test's own, as <see cref="Broker.BindQueueAsync"/> makes one, asking for a short lock; answers
    /// the lock the emulator reports for it. Its one rule lets in the experiment's own messages alone: other tests publish
    /// on the same topic while it runs (Organisation's pharmacy registrations), and a message of theirs would be taken for
    /// the experiment's.
    /// </summary>
    private static async Task<(string Topic, string Subscription, TimeSpan LockDuration)> CreateSubscriptionAsync(
        BrokerConnection connection,
        string[] messageIds,
        CancellationToken cancellationToken)
    {
        await Broker.WaitForExchangeAsync(connection, PharmacyRegistered, cancellationToken);
        var topic = Broker.Topic(PharmacyRegistered);
        var subscription = $"test-{Guid.CreateVersion7():N}"[..30];
        var onlyTheseMessages = new CreateRuleOptions(
            "experiment",
            new SqlRuleFilter($"sys.MessageId IN ({string.Join(", ", messageIds.Select(id => $"'{id}'"))})"));
        await connection.Administration.CreateSubscriptionAsync(
            new CreateSubscriptionOptions(topic, subscription) { LockDuration = RequestedLock },
            onlyTheseMessages,
            cancellationToken);
        var created = await connection.Administration.GetSubscriptionAsync(topic, subscription, cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine($"Subscription {topic}/{subscription}: lock {created.Value.LockDuration.TotalSeconds} s (asked for {RequestedLock.TotalSeconds} s).");
        return (topic, subscription, created.Value.LockDuration);
    }

    /// <summary>The ids of the messages an experiment sends, known before its subscription's rule is made.</summary>
    private static string[] Ids(int count) => [.. Enumerable.Range(
        0,
        count).Select(_ => Guid.CreateVersion7().ToString())];

    private async Task SendAsync(
        string[] messageIds,
        CancellationToken cancellationToken)
    {
        foreach (var id in messageIds)
        {
            await Broker.SendAsync(
                aspire,
                PharmacyRegistered,
                new Registered(Guid.CreateVersion7(), $"Apotheke {id}"),
                Guid.Parse(id),
                cancellationToken);
        }
    }

    /// <summary>
    /// Receives until every wanted message has come or the time is up, completing whatever comes, and answers when each
    /// wanted one came, measured from <paramref name="since"/>, and with which delivery count.
    /// </summary>
    private static async Task<IReadOnlyList<Arrival>> ReceiveAsync(
        ServiceBusReceiver receiver,
        string[] wanted,
        long since,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        List<Arrival> arrivals = [];
        while (arrivals.Count < wanted.Length && TimeProvider.System.GetElapsedTime(since) < within)
        {
            var received = await receiver.ReceiveMessagesAsync(20, ReceiveWait, cancellationToken);
            foreach (var message in received)
            {
                if (wanted.Contains(message.MessageId) && arrivals.TrueForAll(arrival => arrival.MessageId != message.MessageId))
                {
                    var otherArrival = new Arrival(
                        message.MessageId,
                        message.DeliveryCount,
                        TimeProvider.System.GetElapsedTime(since));
                    arrivals.Add(otherArrival);
                }

                await receiver.CompleteMessageAsync(message, cancellationToken);
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"Arrivals: {(arrivals.Count == 0 ? "none" : string.Join("; ", arrivals))}");
        return arrivals;
    }

    private static string Describe(
        IReadOnlyList<Arrival> arrivals,
        TimeSpan lockDuration) =>
        arrivals.Count == 0
            ? $"none came back (lock {lockDuration.TotalSeconds} s)"
            : string.Join(
                "; ",
                arrivals.Select(arrival => $"{arrival.MessageId} as delivery {arrival.DeliveryCount} after {arrival.After.TotalSeconds:0.0} s")) + $" (lock {lockDuration.TotalSeconds} s)";

    private sealed record Registered(
        Guid PharmacyId,
        string Name);

    private sealed record Arrival(
        string MessageId,
        int DeliveryCount,
        TimeSpan After);
}
