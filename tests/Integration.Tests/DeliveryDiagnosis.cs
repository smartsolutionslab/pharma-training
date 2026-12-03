using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the run knows of an envelope an inbox wait gave up on (#590): whether the service received it, from its receive
/// log, and the service's last log line. Each fact is read within a bound of its own and fails soft, so it never hides the
/// timeout it explains.
/// </summary>
internal static class DeliveryDiagnosis
{
    private static readonly TimeSpan PartTimeout = TimeSpan.FromSeconds(15);

    public static async Task<string> DescribeAsync(AspireFixture aspire, string service, Guid messageId, CancellationToken cancellationToken)
    {
        Ensure.That(aspire).IsNotNull();
        Ensure.That(service).IsNotNullOrWhiteSpace();
        Ensure.That(messageId).IsNotEmpty();

        List<string> parts =
        [
            await PartAsync("Receipt", _ => Task.FromResult(Received(aspire, service, messageId)), cancellationToken),
            await PartAsync("Last line", _ => Task.FromResult(LastLine(aspire, service)), cancellationToken),
        ];
        return string.Join(' ', parts);
    }

    /// <summary>Whether, when and how often the service's receive log named the envelope.</summary>
    private static string Received(AspireFixture aspire, string service, Guid messageId) =>
        aspire.ServiceLogs.ReceiptOf(service, messageId) is { } receipt
            ? string.Create(CultureInfo.InvariantCulture, $"Received by {service}: at {receipt.SeenAt:O}, {receipt.Times} time(s); last: {receipt.Line.Trim()}.")
            : $"Received by {service}: never; its log has no \"{ServiceLogs.ReceiptPrefix}{messageId}\".";

    /// <summary>The service's last log line and when the fixture saw it; long before the timeout, the host stopped logging.</summary>
    private static string LastLine(AspireFixture aspire, string service) =>
        aspire.ServiceLogs.LastLineOf(service) is { } last
            ? string.Create(CultureInfo.InvariantCulture, $"{service}'s last log line, at {last.SeenAt:O}: {last.Content.Trim()}")
            : $"{service} has logged nothing this run.";

    /// <summary>One fact, read within its own bound; a fact that cannot be read says why instead.</summary>
    private static async Task<string> PartAsync(string part, Func<CancellationToken, Task<string>> read, CancellationToken cancellationToken)
    {
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(PartTimeout);
        try
        {
            return await read(bounded.Token).WaitAsync(PartTimeout, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return $"{part} could not be read: {exception.GetType().Name}: {exception.Message}";
        }
    }
}
