using System.Globalization;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The one wait until a service's durable inbox has handled an envelope (#590), in place of a loop per module. When it
/// times out, the message says, after the inbox's status, what the run knows of the envelope's delivery
/// (<see cref="DeliveryDiagnosis"/>), so a late delivery can be told from a lost one.
/// </summary>
internal static class InboxWait
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Waits up to <see cref="Broker.DeliveryTimeout"/> until the service's inbox holds the envelope as handled.</summary>
    public static Task WaitUntilHandledAsync(
        AspireFixture aspire,
        string service,
        Guid messageId,
        CancellationToken cancellationToken) =>
        WaitUntilHandledAsync(aspire, service, messageId, Broker.DeliveryTimeout, cancellationToken);

    /// <summary>Waits up to <paramref name="timeout"/> until the service's inbox holds the envelope as handled.</summary>
    public static async Task WaitUntilHandledAsync(
        AspireFixture aspire,
        string service,
        Guid messageId,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        Ensure.That(aspire).IsNotNull();
        Ensure.That(service).IsNotNullOrWhiteSpace();

        await using var connection = await WolverineStorageRows.OpenAsync(aspire, service, cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                "select status from wolverine.wolverine_incoming_envelopes where id = @id",
                connection);
            command.Parameters.AddWithValue("id", messageId);
            var status = await command.ExecuteScalarAsync(cancellationToken) as string;
            if (status == "Handled") return;

            if (TimeProvider.System.GetElapsedTime(started) >= timeout)
            {
                var module = char.ToUpper(service[0], CultureInfo.InvariantCulture) + service[1..];
                throw new TimeoutException($"{module}'s inbox held envelope {messageId} as {status ?? "nothing"}, not Handled, after {timeout.TotalSeconds} s. {await DeliveryDiagnosis.DescribeAsync(aspire, service, messageId, cancellationToken)}");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }
}
