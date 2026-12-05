using System.Globalization;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Host.Messaging;
using Wolverine;
using Wolverine.AzureServiceBus;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The receive log around the Service Bus mapping (#590): every message a listener takes is logged at <c>Debug</c>, after it
/// is mapped and before the inbox stores it, with what tells a late delivery from a lost one; where <c>Debug</c> is off,
/// nothing is logged.
/// </summary>
public class ReceivedEnvelopeLogTests
{
    private const string RetiredType = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionRetiredV1";

    private static readonly Uri Listener = new("asb://topic/t/learning");

    [Fact]
    public void A_taken_message_is_logged_at_debug_with_its_envelope_type_listener_and_delivery()
    {
        var id = Guid.CreateVersion7();
        var logger = new FakeLogger<ReceivedEnvelopeLog>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 9, 15, 30, TimeSpan.Zero));
        List<int> recordsWhenMapped = [];
        var inner = Mapping(id, () => recordsWhenMapped.Add(logger.Collector.Count));
        var messageId = Guid.CreateVersion7().ToString();
        var enqueued = new DateTimeOffset(2026, 12, 3, 9, 15, 0, TimeSpan.Zero);
        var envelope = new Envelope();

        new ReceivedEnvelopeLog(
            inner,
            Listener,
            logger,
            time).MapIncomingToEnvelope(
            envelope,
            Received(messageId, 3, enqueued));

        logger.Collector.Count.ShouldBe(1);
        var record = logger.Collector.LatestRecord;
        record.Level.ShouldBe(LogLevel.Debug);
        record.Message.ShouldStartWith(ReceivedEnvelopeLog.Prefix + id);
        record.Message.ShouldContain(RetiredType);
        record.Message.ShouldContain("asb://topic/t/learning");
        record.Message.ShouldContain(messageId);
        record.Message.ShouldContain("delivery 3");
        record.Message.ShouldContain(time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        recordsWhenMapped.ShouldBe([0], "The inner mapper is called once, before the record.");
    }

    [Fact]
    public void Nothing_is_logged_where_debug_is_off()
    {
        var id = Guid.CreateVersion7();
        var collector = FakeLogCollector.Create(new FakeLogCollectorOptions { FilteredLevels = { LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical } });
        var logger = new FakeLogger<ReceivedEnvelopeLog>(collector);
        logger.ControlLevel(LogLevel.Trace, false);
        logger.ControlLevel(LogLevel.Debug, false);
        var envelope = new Envelope();

        new ReceivedEnvelopeLog(Mapping(id, () => { }), Listener, logger, new FakeTimeProvider())
            .MapIncomingToEnvelope(envelope, Received(Guid.CreateVersion7().ToString(), 1, DateTimeOffset.UnixEpoch));

        logger.Collector.Count.ShouldBe(0);
        envelope.Id.ShouldBe(id);
        envelope.MessageType.ShouldBe(RetiredType);
    }

    [Fact]
    public void An_outgoing_message_is_mapped_by_the_inner_mapper_alone()
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        var logger = new FakeLogger<ReceivedEnvelopeLog>();
        var envelope = new Envelope();
        var outgoing = new ServiceBusMessage();

        new ReceivedEnvelopeLog(
            inner,
            Listener,
            logger,
            new FakeTimeProvider()).MapEnvelopeToOutgoing(
            envelope,
            outgoing);

        inner.Received(1).MapEnvelopeToOutgoing(envelope, outgoing);
        inner.DidNotReceiveWithAnyArgs().MapIncomingToEnvelope(default!, default!);
        logger.Collector.Count.ShouldBe(0);
    }

    /// <summary>A mapping that gives the envelope its id and type, as Wolverine's does, and says when it ran.</summary>
    private static IAzureServiceBusEnvelopeMapper Mapping(
        Guid id,
        Action mapped)
    {
        var inner = Substitute.For<IAzureServiceBusEnvelopeMapper>();
        inner.When(mapper => mapper.MapIncomingToEnvelope(Arg.Any<Envelope>(), Arg.Any<ServiceBusReceivedMessage>()))
            .Do(call =>
            {
                var envelope = call.Arg<Envelope>();
                envelope.Id = id;
                envelope.MessageType = RetiredType;
                mapped();
            });
        return inner;
    }

    private static ServiceBusReceivedMessage Received(
        string messageId,
        int deliveryCount,
        DateTimeOffset enqueued) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"),
            messageId: messageId,
            deliveryCount: deliveryCount,
            enqueuedTime: enqueued);
}
