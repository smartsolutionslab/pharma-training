using Azure.Messaging.ServiceBus;
using Wolverine;
using Wolverine.AzureServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// Logs at <c>Debug</c> every message a Service Bus listener takes, after it is mapped and before the durable inbox stores
/// it, so a test that waits for an envelope can tell a late delivery from a lost one (#590). Wolverine itself logs a receipt
/// only once the inbox has stored the envelope. No committed setting turns <c>Debug</c> on; the integration tests' fixture
/// does, for this category alone.
/// </summary>
public sealed partial class ReceivedEnvelopeLog : IAzureServiceBusEnvelopeMapper
{
    /// <summary>What every line of this log starts with; the integration tests' fixture parses the envelope id after it.</summary>
    public const string Prefix = "Service Bus delivered envelope ";

    private readonly IAzureServiceBusEnvelopeMapper inner;

    private readonly Uri listener;

    private readonly ILogger<ReceivedEnvelopeLog> logger;

    private readonly TimeProvider time;

    public ReceivedEnvelopeLog(
        IAzureServiceBusEnvelopeMapper inner,
        Uri listener,
        ILogger<ReceivedEnvelopeLog> logger,
        TimeProvider time)
    {
        Ensure.That(inner).IsNotNull();
        Ensure.That(listener).IsNotNull();
        Ensure.That(logger).IsNotNull();
        Ensure.That(time).IsNotNull();

        this.inner = inner;
        this.listener = listener;
        this.logger = logger;
        this.time = time;
    }

    public void MapEnvelopeToOutgoing(
        Envelope envelope,
        ServiceBusMessage outgoing) => inner.MapEnvelopeToOutgoing(envelope, outgoing);

    public void MapIncomingToEnvelope(
        Envelope envelope,
        ServiceBusReceivedMessage incoming)
    {
        Ensure.That(envelope).IsNotNull();
        Ensure.That(incoming).IsNotNull();

        // Mapped first, so the line names the id the inbox stores and the type Wolverine dispatches by.
        inner.MapIncomingToEnvelope(envelope, incoming);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            var receivedAt = time.GetUtcNow();
            Delivered(
                envelope.Id,
                envelope.MessageType,
                receivedAt,
                listener,
                incoming.MessageId,
                incoming.EnqueuedTime,
                incoming.DeliveryCount);
        }
    }

    [LoggerMessage(EventId = 590, Level = LogLevel.Debug, Message = Prefix + "{EnvelopeId} ({MessageType}) at {ReceivedAt:O} through {Listener}: message {MessageId}, enqueued {EnqueuedAt:O}, delivery {DeliveryCount}")]
    private partial void Delivered(
        Guid envelopeId,
        string? messageType,
        DateTimeOffset receivedAt,
        Uri listener,
        string messageId,
        DateTimeOffset enqueuedAt,
        int deliveryCount);
}
