namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #590: every service host logs each message it takes from Service Bus, before its inbox stores it, and the fixture keeps
/// those lines, so an inbox wait that times out can say whether the service ever received the envelope.
/// </summary>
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

        await Broker.SendAsync(aspire, LearningDatabase.RetiredType, LearningDatabase.Retired(published), messageId, cancellationToken);
        await LearningDatabase.WaitUntilHandledAsync(aspire, messageId, cancellationToken);

        var receipt = aspire.ServiceLogs.ReceiptOf("learning", messageId);
        receipt.ShouldNotBeNull($"learning's log never mentioned envelope {messageId} as delivered from Service Bus.");
        receipt.Line.ShouldContain(LearningsRetirementListener);
    }
}
