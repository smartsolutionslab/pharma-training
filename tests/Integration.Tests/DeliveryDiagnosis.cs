namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the run knows of an envelope an inbox wait gave up on (#590): whether the service received it, where it sits in the
/// module's subscriptions, and the service's last log line. Red-first stub: it says nothing yet.
/// </summary>
internal static class DeliveryDiagnosis
{
    public static Task<string> DescribeAsync(AspireFixture aspire, string service, Guid messageId, CancellationToken cancellationToken)
    {
        Ensure.That(aspire).IsNotNull();
        Ensure.That(service).IsNotNullOrWhiteSpace();
        Ensure.That(messageId).IsNotEmpty();
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(string.Empty);
    }
}
