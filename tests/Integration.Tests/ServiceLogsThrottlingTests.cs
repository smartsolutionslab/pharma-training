namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #590: the run's log index counts each service's lines that name Service Bus throttling (the emulator's error 50002,
/// reason <c>ServiceBusy</c>), with the first and last time seen, so a timed-out inbox wait can say whether the broker held
/// deliveries back. Read from lines alone; no app is started.
/// </summary>
[Trait("Scope", "Platform")]
public class ServiceLogsThrottlingTests
{
    private static readonly DateTimeOffset First = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_service_that_logged_no_throttling_has_none()
    {
        var logs = ServiceLogs.Unwatched();

        logs.Record("learning", "Now listening on: http://localhost:5000", First);

        logs.ThrottlingOf("learning").ShouldBeNull();
    }

    [Fact]
    public void Lines_naming_throttling_are_counted_with_the_first_and_last_time_seen()
    {
        var logs = ServiceLogs.Unwatched();
        var last = First.AddSeconds(12);

        logs.Record(
            "learning",
            "Azure.Messaging.ServiceBus.ServiceBusException: The request was terminated because the entity is being throttled. Error code : 50002. (ServiceBusy)",
            First);
        logs.Record("learning", "Now listening on: http://localhost:5000", First.AddSeconds(5));
        logs.Record("learning", "Error receiving from asb://topic/x/learning (ServiceBusy)", last);
        logs.Record("catalog", "The request was terminated because the entity is being throttled.", last);

        logs.ThrottlingOf("learning").ShouldBe(new Throttling(2, First, last));
    }

    [Fact]
    public void An_envelope_id_holding_50002_is_not_throttling()
    {
        var logs = ServiceLogs.Unwatched();

        logs.Record(
            "learning",
            "Service Bus delivered envelope 01a23b53-5000-2abc-8000-500020000000 (X) at now",
            First);

        logs.ThrottlingOf("learning").ShouldBeNull();
    }
}
