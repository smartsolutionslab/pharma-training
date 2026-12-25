using Azure.Messaging.ServiceBus;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SmartSolutionsLab.PharmaTraining.Host.Messaging;
using Wolverine;
using Wolverine.AzureServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// What the guard around Wolverine's Service Bus mapping keeps of ADR 0011's mapper (docs/adr/0053): a message Wolverine
/// cannot read, or that is no module's event in JSON, gets a type no handler has, under the id its publisher gave it, so it
/// is dead-lettered and can be found; and a control character in the publisher's source is escaped before it reaches a text
/// column of the dead letters (#230, #232, #338).
/// </summary>
public class IncomingEnvelopeGuardTests
{
    private const string MembershipStarted = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";

    [Theory]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(FormatException))]
    public void A_message_wolverine_cannot_read_is_refused_under_its_publishers_id(Type failure)
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(_ => throw (Exception)Activator.CreateInstance(failure)!);
        var id = Guid.CreateVersion7();
        var envelope = new Envelope();

        new IncomingEnvelopeGuard(inner).MapIncomingToEnvelope(
            envelope,
            Received(MembershipStarted, "application/json", id));

        envelope.Id.ShouldBe(id);
        envelope.Data.ShouldBe(
            System.Text.Encoding.UTF8.GetBytes("{}"),
            "The inbox cannot store a refused envelope without its body.");
        envelope.MessageType.ShouldBe(IncomingEnvelopeGuard.RefusedMessageType);
        envelope.Headers[IncomingEnvelopeGuard.RefusedTypeHeader].ShouldNotBeNull().ShouldContain(failure.Name);
    }

    [Theory]
    [InlineData("scheduled-envelope", "binary/envelope")]
    [InlineData("SmartSolutionsLab.PharmaTraining.Host.Messaging.ForgedPublisherException", "application/json")]
    [InlineData(MembershipStarted + "\0", "application/json")]
    [InlineData(MembershipStarted, "text/plain")]
    [InlineData(null, "application/json")]
    public void A_message_that_is_no_modules_event_in_json_gets_a_type_no_handler_has(
        string? subject,
        string contentType)
    {
        var envelope = new Envelope();

        new IncomingEnvelopeGuard(Passing(subject)).MapIncomingToEnvelope(
            envelope,
            Received(subject, contentType, Guid.CreateVersion7()));

        envelope.MessageType.ShouldBe(IncomingEnvelopeGuard.RefusedMessageType);
        envelope.Headers[IncomingEnvelopeGuard.RefusedTypeHeader].ShouldNotBeNull().ShouldNotContain("\0");
    }

    [Fact]
    public void A_modules_event_in_json_keeps_its_type()
    {
        var envelope = new Envelope();

        new IncomingEnvelopeGuard(Passing(MembershipStarted)).MapIncomingToEnvelope(
            envelope,
            Received(MembershipStarted, "application/json", Guid.CreateVersion7()));

        envelope.MessageType.ShouldBe(MembershipStarted);
        envelope.Headers.ShouldNotContainKey(IncomingEnvelopeGuard.RefusedTypeHeader);
    }

    [Fact]
    public void A_message_that_asks_for_a_reply_is_refused_and_its_reply_uri_removed()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                var envelope = call.Arg<Envelope>();
                envelope.MessageType = MembershipStarted;
                envelope.Headers["reply-uri"] = "not a uri";
            });
        var mapped = new Envelope();

        new IncomingEnvelopeGuard(inner).MapIncomingToEnvelope(
            mapped,
            Received(MembershipStarted, "application/json", Guid.CreateVersion7()));

        mapped.MessageType.ShouldBe(IncomingEnvelopeGuard.RefusedMessageType);
        mapped.Headers.ShouldNotContainKey("reply-uri");
    }

    [Fact]
    public void A_reply_address_the_mapping_read_from_anywhere_else_is_refused_and_cleared()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                var envelope = call.Arg<Envelope>();
                envelope.MessageType = MembershipStarted;
                envelope.ContentType = "application/json";
                envelope.ReplyUri = new Uri("asb://topic/someone-elses-topic");
            });
        var mapped = new Envelope();

        new IncomingEnvelopeGuard(inner).MapIncomingToEnvelope(
            mapped,
            Received(MembershipStarted, "application/json", Guid.CreateVersion7()));

        mapped.MessageType.ShouldBe(IncomingEnvelopeGuard.RefusedMessageType);
        mapped.ReplyUri.ShouldBeNull();
    }

    [Fact]
    public void A_control_character_in_the_publishers_source_is_escaped()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                var envelope = call.Arg<Envelope>();
                envelope.MessageType = MembershipStarted;
                envelope.Source = "pharma\0source";
            });
        var mapped = new Envelope();

        new IncomingEnvelopeGuard(inner).MapIncomingToEnvelope(
            mapped,
            Received(MembershipStarted, "application/json", Guid.CreateVersion7()));

        mapped.Source.ShouldBe("pharma\\u0000source");
    }

    [Fact]
    public void Control_characters_in_the_saga_id_are_escaped_so_the_event_can_be_dead_lettered()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                var envelope = call.Arg<Envelope>();
                envelope.MessageType = MembershipStarted;
                envelope.SagaId = "saga\0id";
            });
        var mapped = new Envelope();

        new IncomingEnvelopeGuard(inner).MapIncomingToEnvelope(
            mapped,
            Received(MembershipStarted, "application/json", Guid.CreateVersion7()));

        mapped.SagaId.ShouldBe("saga\\u0000id");
    }

    [Fact]
    public void Sending_is_wolverines_own_mapping()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        var envelope = new Envelope();
        var outgoing = new ServiceBusMessage();

        new IncomingEnvelopeGuard(inner).MapEnvelopeToOutgoing(envelope, outgoing);

        inner.Received(1).MapEnvelopeToOutgoing(envelope, outgoing);
    }

    /// <summary>A mapping that reads the subject as the type and the content type as is, as Wolverine's does.</summary>
    private static IAzureServiceBusEnvelopeMapper Passing(string? subject)
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                call.Arg<Envelope>().MessageType = subject;
                call.Arg<Envelope>().ContentType = call.Arg<ServiceBusReceivedMessage>().ContentType;
            });
        return inner;
    }

    private static ServiceBusReceivedMessage Received(
        string? subject,
        string contentType,
        Guid id) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"),
            messageId: id.ToString(),
            subject: subject,
            contentType: contentType);
}
