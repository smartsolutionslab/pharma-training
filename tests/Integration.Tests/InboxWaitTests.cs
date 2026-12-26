namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #590: an inbox wait that times out says what the run knows of the envelope's delivery, after the inbox's status: whether
/// the service received it, where it sits in the module's subscriptions, and the service's last log line. An envelope never
/// sent is in none of them and was never received.
/// </summary>
[Trait("Module", "Learning")]
public class InboxWaitTests(AspireFixture aspire)
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task A_wait_for_an_envelope_never_sent_fails_saying_it_was_never_received_and_naming_the_last_log_line()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var timeout = await Should.ThrowAsync<TimeoutException>(() => InboxWait.WaitUntilHandledAsync(
            aspire,
            "learning",
            Guid.CreateVersion7(),
            ShortWait,
            cancellationToken));

        timeout.Message.ShouldContain("Learning's inbox held envelope", Case.Sensitive);
        timeout.Message.ShouldContain("as nothing, not Handled, after 3 s.", Case.Sensitive);
        timeout.Message.ShouldContain("Received by learning: never", Case.Sensitive);
        timeout.Message.ShouldContain("learning's last log line, at ", Case.Sensitive);
    }

    [Fact]
    public async Task A_wait_for_an_envelope_never_sent_counts_the_modules_subscriptions_and_finds_it_in_none()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var timeout = await Should.ThrowAsync<TimeoutException>(() => InboxWait.WaitUntilHandledAsync(
            aspire,
            "learning",
            Guid.CreateVersion7(),
            ShortWait,
            cancellationToken));

        timeout.Message.ShouldContain("learning's subscriptions: ", Case.Sensitive);
        timeout.Message.ShouldContain(" dead-lettered in ", Case.Sensitive);
        timeout.Message.ShouldContain("the envelope is in none of them.", Case.Sensitive);
    }

    [Fact]
    public async Task A_timed_out_wait_says_whether_the_service_logged_service_bus_throttling()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var timeout = await Should.ThrowAsync<TimeoutException>(() => InboxWait.WaitUntilHandledAsync(
            aspire,
            "learning",
            Guid.CreateVersion7(),
            ShortWait,
            cancellationToken));

        timeout.Message.ShouldContain("learning's Service Bus throttling: ", Case.Sensitive);
    }
}
