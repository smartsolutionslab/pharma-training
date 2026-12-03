using Azure.Messaging.ServiceBus;
using Wolverine;
using Wolverine.AzureServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// Logs at <c>Debug</c> every message a Service Bus listener takes, before the durable inbox stores it, so a test that waits
/// for an envelope can tell a late delivery from a lost one (#590). Red-first stub: it delegates and logs nothing yet.
/// </summary>
public sealed class ReceivedEnvelopeLog : IAzureServiceBusEnvelopeMapper
{
    /// <summary>What every line of this log starts with; the integration tests' fixture parses the envelope id after it.</summary>
    public const string Prefix = "Service Bus delivered envelope ";

    private readonly IAzureServiceBusEnvelopeMapper inner;

    public ReceivedEnvelopeLog(IAzureServiceBusEnvelopeMapper inner, Uri listener, ILogger<ReceivedEnvelopeLog> logger, TimeProvider time)
    {
        Ensure.That(inner).IsNotNull();
        Ensure.That(listener).IsNotNull();
        Ensure.That(logger).IsNotNull();
        Ensure.That(time).IsNotNull();

        this.inner = inner;
    }

    public void MapEnvelopeToOutgoing(Envelope envelope, ServiceBusMessage outgoing) => inner.MapEnvelopeToOutgoing(envelope, outgoing);

    public void MapIncomingToEnvelope(Envelope envelope, ServiceBusReceivedMessage incoming)
    {
        Ensure.That(envelope).IsNotNull();
        Ensure.That(incoming).IsNotNull();

        inner.MapIncomingToEnvelope(envelope, incoming);
    }
}
