using System.Globalization;
using Aspire.Hosting;
using Azure.Messaging.ServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the run knows of an envelope an inbox wait gave up on (#590): whether the service received it, from its receive
/// log; how many messages the module's subscriptions and their dead-letter queues hold and whether the envelope is among
/// them, by peeking, which takes no lock and removes nothing; and the service's last log line. Each fact is read within a
/// bound of its own and fails soft, so it never hides the timeout it explains.
/// </summary>
internal static class DeliveryDiagnosis
{
    /// <summary>How many messages one peek asks for.</summary>
    private const int PeekPage = 250;

    /// <summary>Where a peek stops counting a queue, and says <c>≥5000</c>.</summary>
    private const int PeekLimit = 5000;

    private static readonly TimeSpan PartTimeout = TimeSpan.FromSeconds(15);

    public static async Task<string> DescribeAsync(
        AspireFixture aspire,
        string service,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        Ensure.That(aspire).IsNotNull();
        Ensure.That(service).IsNotNullOrWhiteSpace();
        Ensure.That(messageId).IsNotEmpty();

        List<string> parts =
        [
            await PartAsync("Receipt", _ => Task.FromResult(Received(aspire, service, messageId)), cancellationToken),
            await PartAsync(
                "Subscriptions",
                bounded => SubscriptionsAsync(aspire, service, messageId, bounded),
                cancellationToken),
            await PartAsync("Throttling", _ => Task.FromResult(Throttled(aspire, service)), cancellationToken),
            await PartAsync("Last line", _ => Task.FromResult(LastLine(aspire, service)), cancellationToken),
        ];
        return string.Join(' ', parts);
    }

    /// <summary>Whether, when and how often the service's receive log named the envelope.</summary>
    private static string Received(
        AspireFixture aspire,
        string service,
        Guid messageId) =>
        aspire.ServiceLogs.ReceiptOf(service, messageId) is { } receipt
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Received by {service}: at {receipt.SeenAt:O}, {receipt.Times} time(s); last: {receipt.Line.Trim()}.")
            : $"Received by {service}: never; its log has no \"{ServiceLogs.ReceiptPrefix}{messageId}\".";

    /// <summary>
    /// The module's subscription to each topic it consumes, and its dead-letter queue, counted by peeking. Where the emulator
    /// refuses a peek, the management endpoint's counts stand in, which cannot say where the envelope is.
    /// </summary>
    private static async Task<string> SubscriptionsAsync(
        AspireFixture aspire,
        string service,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var subscription = Aspire.Hosting.Messaging.Subscription(service);
        var topics = MessagingTopology.Of(service).Consumed.Select(Aspire.Hosting.Messaging.Topic).ToList();
        List<SubscriptionCount> counts = [];
        try
        {
            foreach (var topic in topics)
            {
                var active = await PeekAsync(
                    connection.Client,
                    topic,
                    subscription,
                    SubQueue.None,
                    messageId,
                    cancellationToken);
                var deadLettered = await PeekAsync(
                    connection.Client,
                    topic,
                    subscription,
                    SubQueue.DeadLetter,
                    messageId,
                    cancellationToken);
                counts.Add(new SubscriptionCount(topic, active, deadLettered));
            }
        }
        catch (ServiceBusException refused)
        {
            return await CountedByManagementAsync(
                connection,
                service,
                subscription,
                topics,
                refused,
                cancellationToken);
        }

        return $"{Summary(service, counts.Count, Total(counts.Select(count => count.Active)), Total(counts.Select(count => count.DeadLettered)))}{Detail(counts.Select(count => (count.Topic, count.Active.ToString(), count.DeadLettered.ToString(), count.Active.Messages + count.DeadLettered.Messages > 0)))}; {Position(counts)}";
    }

    /// <summary>Where the envelope sits in the peeked queues, as the diagnosis says it.</summary>
    internal static string Position(IReadOnlyList<SubscriptionCount> counts)
    {
        var where = counts.Where(count => count.Active.HoldsEnvelope).Select(count => $"active in {count.Topic}")
            .Concat(counts.Where(count => count.DeadLettered.HoldsEnvelope).Select(count => $"dead-lettered in {count.Topic}"))
            .ToList();
        if (where.Count > 0) return $"the envelope is {string.Join(", ", where)}.";

        // A peek that stopped at its limit has not seen every message: the envelope may be among those after it.
        var capped = counts.Where(count => count.Active.Capped).Select(count => $"active in {count.Topic}")
            .Concat(counts.Where(count => count.DeadLettered.Capped).Select(count => $"dead-lettered in {count.Topic}"))
            .ToList();
        return capped.Count == 0
            ? "the envelope is in none of them."
            : $"the envelope is not among the messages peeked, but {string.Join(", ", capped)} was peeked only to its limit, so where it is is unknown.";
    }

    /// <summary>Counts one queue of the subscription by peeking a page at a time, up to <see cref="PeekLimit"/> messages.</summary>
    internal static async Task<PeekedQueue> PeekAsync(
        ServiceBusClient client,
        string topic,
        string subscription,
        SubQueue queue,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        await using var receiver = client.CreateReceiver(
            topic,
            subscription,
            new ServiceBusReceiverOptions { PrefetchCount = 0, SubQueue = queue });
        var envelope = messageId.ToString();
        var messages = 0;
        var holdsEnvelope = false;
        long? from = null;
        while (messages < PeekLimit)
        {
            var page = await receiver.PeekMessagesAsync(PeekPage, from, cancellationToken);
            if (page.Count == 0) return new PeekedQueue(messages, false, holdsEnvelope);

            messages += page.Count;
            holdsEnvelope |= page.Any(message => string.Equals(
                message.MessageId,
                envelope,
                StringComparison.OrdinalIgnoreCase));
            from = page[^1].SequenceNumber + 1;
        }

        return new PeekedQueue(messages, true, holdsEnvelope);
    }

    /// <summary>The management endpoint's counts of each subscription, where the emulator refused to peek.</summary>
    private static async Task<string> CountedByManagementAsync(
        BrokerConnection connection,
        string service,
        string subscription,
        IReadOnlyList<string> topics,
        ServiceBusException refused,
        CancellationToken cancellationToken)
    {
        List<(string Topic, long Active, long DeadLettered)> counts = [];
        foreach (var topic in topics)
        {
            var properties = (await connection.Administration.GetSubscriptionRuntimePropertiesAsync(
                topic,
                subscription,
                cancellationToken)).Value;
            counts.Add((topic, properties.ActiveMessageCount, properties.DeadLetterMessageCount));
        }

        var active = counts.Sum(count => count.Active).ToString(CultureInfo.InvariantCulture);
        var deadLettered = counts.Sum(count => count.DeadLettered).ToString(CultureInfo.InvariantCulture);
        return $"{Summary(service, counts.Count, active, deadLettered)}{Detail(counts.Select(count => (count.Topic, count.Active.ToString(CultureInfo.InvariantCulture), count.DeadLettered.ToString(CultureInfo.InvariantCulture), count.Active + count.DeadLettered > 0)))}; position unknown, since the emulator refused a peek ({refused.Reason}: {refused.Message}).";
    }

    private static string Summary(
        string service,
        int topics,
        string active,
        string deadLettered) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{service}'s subscriptions: {active} active, {deadLettered} dead-lettered in {topics} topic(s)");

    /// <summary>Each topic whose subscription holds anything, in parentheses; nothing where all are empty.</summary>
    private static string Detail(IEnumerable<(string Topic, string Active, string DeadLettered, bool Holds)> counts)
    {
        var holding = counts.Where(count => count.Holds).Select(count => $"{count.Topic}: {count.Active} active, {count.DeadLettered} dead-lettered").ToList();
        return holding.Count == 0 ? string.Empty : $" ({string.Join("; ", holding)})";
    }

    /// <summary>The queues' messages together, with <c>≥</c> where any peek stopped at its limit.</summary>
    private static string Total(IEnumerable<PeekedQueue> queues)
    {
        var all = queues.ToList();
        return new PeekedQueue(all.Sum(queue => queue.Messages), all.Exists(queue => queue.Capped), false).ToString();
    }

    /// <summary>Whether the service's log named Service Bus throttling this run, which holds deliveries back, and when.</summary>
    private static string Throttled(
        AspireFixture aspire,
        string service) =>
        aspire.ServiceLogs.ThrottlingOf(service) is { } throttled
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{service}'s Service Bus throttling: {throttled.Lines} line(s), first at {throttled.FirstSeenAt:O}, last at {throttled.LastSeenAt:O}.")
            : $"{service}'s Service Bus throttling: none in its log this run.";

    /// <summary>The service's last log line and when the fixture saw it; long before the timeout, the host stopped logging.</summary>
    private static string LastLine(
        AspireFixture aspire,
        string service) =>
        aspire.ServiceLogs.LastLineOf(service) is { } last
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{service}'s last log line, at {last.SeenAt:O}: {last.Content.Trim()}")
            : $"{service} has logged nothing this run.";

    /// <summary>One fact, read within its own bound; a fact that cannot be read says why instead.</summary>
    private static async Task<string> PartAsync(
        string part,
        Func<CancellationToken, Task<string>> read,
        CancellationToken cancellationToken)
    {
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(PartTimeout);
        try
        {
            return await read(bounded.Token).WaitAsync(PartTimeout, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return $"{part} could not be read: {exception.GetType().Name}: {exception.Message}";
        }
    }
}
