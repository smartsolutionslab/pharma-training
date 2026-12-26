using System.Globalization;
using System.Text;
using Azure.Messaging.ServiceBus;
using Wolverine;
using Wolverine.AzureServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// Wolverine's own Azure Service Bus mapping, guarded on receipt (docs/adr/0053, keeping what ADR 0011's mapper did besides
/// the broker user): anything but a module's integration event in JSON gets a type no handler has, so no handler of
/// Wolverine's own takes it and it is dead-lettered; a message Wolverine's mapping cannot read is refused the same way rather
/// than retried without end; and the publisher's <c>source</c> and <c>saga-id</c>, which become a dead letter's text columns, have their control
/// characters escaped, since PostgreSQL refuses a NUL there (#230, #232, #338). Which topic an event may come through is
/// <see cref="EventTopics"/>'s check, before every consumer.
/// </summary>
public sealed class IncomingEnvelopeGuard(IAzureServiceBusEnvelopeMapper inner) : IAzureServiceBusEnvelopeMapper
{
    /// <summary>The message type a message that is no module's integration event takes instead of its own: no handler has it.</summary>
    public const string RefusedMessageType = "pharma-training.refused-broker-message";

    /// <summary>The envelope's header holding the type and content type a refused message came with.</summary>
    public const string RefusedTypeHeader = "pharma-refused-message-type";

    /// <summary>The header in which a sender asks for a reply.</summary>
    private const string ReplyUriHeader = "reply-uri";

    /// <summary>The one content type a module's integration event travels in.</summary>
    private const string Json = "application/json";

    public void MapEnvelopeToOutgoing(
        Envelope envelope,
        ServiceBusMessage outgoing)
    {
        Ensure.That(envelope).IsNotNull();
        Ensure.That(outgoing).IsNotNull();

        inner.MapEnvelopeToOutgoing(envelope, outgoing);
    }

    public void MapIncomingToEnvelope(
        Envelope envelope,
        ServiceBusReceivedMessage incoming)
    {
        Ensure.That(envelope).IsNotNull();
        Ensure.That(incoming).IsNotNull();

        // Only a module's integration event, as JSON, travels on Service Bus: judged by the type and content type Wolverine
        // read into the envelope, which is what it dispatches and deserializes by, not by the message's raw properties. Anything else (a scheduled-envelope wrapper,
        // which Wolverine forwards to the destination the envelope inside names, an agent command, any other type) would be
        // handled by Wolverine's own handlers, outside the consumers' chains and their PublisherCheck. So its type is
        // replaced by one no handler has, which Wolverine dead-letters as an unknown message. Nothing may throw out of here:
        // a message Wolverine failed to map is not dead-lettered but tried again, without end.
        try
        {
            inner.MapIncomingToEnvelope(envelope, incoming);
        }
        catch (Exception unreadable)
        {
            // Every exception: Wolverine's mapping promises nothing about what it throws. It stopped before it read the
            // message's id; the envelope's own is a fresh one, under which the dead letter could not be found.
            if (Guid.TryParse(incoming.MessageId, out var id))
            {
                envelope.Id = id;
            }

            // Nor did it read the body, without which the inbox cannot store the envelope to dead-letter it.
            envelope.Data = incoming.Body.ToArray();
            envelope.ContentType = incoming.ContentType;

            Refuse(envelope, incoming, $"unreadable: {unreadable.GetType().Name}: {unreadable.Message}");
        }

        // No service asks another for a reply over Service Bus. A reply-uri a sender sets is parsed when the envelope is
        // stored, and one Wolverine cannot read would fail there, where it could not be dead-lettered and would be tried
        // again without end; so the header is removed and the message refused. Judged by what the mapping read as well,
        // wherever it read it from, so a reply address it takes from another property is refused too.
        var repliedTo = envelope.Headers.Remove(ReplyUriHeader);
        if (repliedTo || envelope.ReplyUri is not null)
        {
            envelope.ReplyUri = null;
            Refuse(envelope, incoming, "a reply over Service Bus, which no service asks for");
        }

        if (envelope.MessageType != RefusedMessageType
            && (EventTopics.ModuleOf(envelope.MessageType) is null || !string.Equals(
                envelope.ContentType,
                Json,
                StringComparison.Ordinal)))
        {
            Refuse(envelope, incoming, "no integration event of a module in " + Json);
        }

        // The publisher's source and saga-id headers become the dead letter's columns of text, which PostgreSQL refuses with a NUL
        // (22021): the event could then never be dead-lettered (#338).
        if (envelope.Source is not null)
        {
            envelope.Source = Printable(envelope.Source);
        }

        if (envelope.SagaId is not null)
        {
            envelope.SagaId = Printable(envelope.SagaId);
        }
    }

    /// <summary>Gives the envelope a type no handler has, keeping what it came with and why it was refused.</summary>
    private static void Refuse(
        Envelope envelope,
        ServiceBusReceivedMessage incoming,
        string reason)
    {
        envelope.Headers[RefusedTypeHeader] = Printable($"{incoming.Subject ?? "(none)"} in {incoming.ContentType ?? "(no content type)"}: {reason}");
        envelope.MessageType = RefusedMessageType;
    }

    /// <summary>The text with every control character written as <c>\uXXXX</c>: PostgreSQL's text columns refuse a NUL.</summary>
    private static string Printable(string text)
    {
        if (!text.Any(char.IsControl)) return text;

        var printable = new StringBuilder(text.Length + 16);
        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                printable.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
            }
            else
            {
                printable.Append(character);
            }
        }

        return printable.ToString();
    }
}
