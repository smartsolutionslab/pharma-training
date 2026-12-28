namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #590: every service host logs each message it takes from Service Bus, before its inbox stores it, and the fixture keeps
/// those lines, so an inbox wait that times out can say whether the service ever received the envelope.
/// </summary>
[Trait("Module", "Learning")]
public class ReceiveLogTests(AspireFixture aspire)
{
    private const string LearningsRetirementListener = "asb://topic/smartsolutionslab.pharmatraining.contracts.editorial.courseversionretiredv1/learning";

    [Fact]
    public async Task A_published_events_envelope_shows_up_in_the_receiving_hosts_log()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // A retirement of a version Learning has not kept yet is harmless (LearningCourseVersionRetirementsTests).
        var published = LearningDatabase.Published(Guid.CreateVersion7());
        var messageId = Guid.CreateVersion7();

        await Broker.SendAsync(
            aspire,
            LearningDatabase.RetiredType,
            LearningDatabase.Retired(published),
            messageId,
            cancellationToken);
        await LearningDatabase.WaitUntilHandledAsync(aspire, messageId, cancellationToken);

        // The host's line reaches the run's log index through the orchestrator's log capture, which may come after the inbox
        // has stored the envelope as Handled: wait a bounded while for it rather than read it once.
        var receipt = await ReceiptAsync("learning", messageId, cancellationToken);
        receipt.ShouldNotBeNull($"learning's log never mentioned envelope {messageId} as delivered from Service Bus.");
        receipt.Line.ShouldContain(LearningsRetirementListener);
    }

    private async Task<Receipt?> ReceiptAsync(
        string service,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(15);
        while (aspire.ServiceLogs.ReceiptOf(service, messageId) is null && TimeProvider.System.GetUtcNow() < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        return aspire.ServiceLogs.ReceiptOf(service, messageId);
    }
}
