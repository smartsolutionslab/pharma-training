using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// An erasure's confirmation survives an SMTP outage without leaving the person behind (#512): the confirmation mail
/// request, which holds the erasure's id beside the person's, is dead-lettered while Mailpit is down and handled once it
/// is replayed; after that no dead letter of Organisation holds the person's id, which the erasure log on purpose keeps
/// apart from the erasure (docs/adr/0036).
/// </summary>
[Collection(nameof(MailOutage))]
[Trait("Module", "Organisation")]
public class OrganisationErasureMailOutageTests(AspireFixture aspire)
{
    private const string MailpitResource = "mailpit";

    // Seven attempts, the waits doubling from 1 to 32 seconds, take about a minute before the dead letter.
    private static readonly TimeSpan DeadLetterTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan MailedTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PurgeTimeout = TimeSpan.FromSeconds(30);

    private static readonly Uri Erasures = new("/organisation/erasures", UriKind.Relative);

    private readonly OrganisationDatabase database = new(aspire);

    [Fact]
    public async Task A_confirmation_dead_lettered_while_smtp_is_down_leaves_no_stored_message_with_the_person_once_replayed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var address = $"erasure-{person:N}@example.com";
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var support = await aspire.CreateHostClientAsync("support");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        await database.InsertMembershipOfPersonAsync(
            pharmacy,
            person,
            address,
            "Active",
            cancellationToken,
            $"Erasure Probe {person:N}");

        await StopMailpitAsync(cancellationToken);
        try
        {
            var erasure = await RequestAsync(support, person, cancellationToken);
            var erasureId = Guid.Parse(erasure.OriginalString.Split('/')[^1]);

            var deadLetter = await database.ErasureConfirmationDeadLetterAsync(
                erasureId,
                DeadLetterTimeout,
                cancellationToken);

            await StartMailpitAsync(cancellationToken);
            await database.ReplayAsync(deadLetter, cancellationToken);
            await WaitUntilMailedAsync(support, erasure, cancellationToken);

            var left = await DeadLettersHoldingAfterAsync(person, cancellationToken);
            left.ShouldBeEmpty($"Organisation's wolverine.wolverine_dead_letters still holds the erased person's id {PurgeTimeout.TotalSeconds:0} s after the replayed confirmation was handled");
        }
        finally
        {
            await StartMailpitAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// #514: the outage keeps the erasure pending, so a second request for the person answers it with 200 and requests no
    /// second confirmation: once the dead letter is replayed, the person's address holds one confirmation mail.
    /// </summary>
    [Fact]
    public async Task A_second_request_during_an_smtp_outage_answers_the_pending_erasure_and_mails_once()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var address = $"erasure-twice-{person:N}@example.com";
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var support = await aspire.CreateHostClientAsync("support");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        await database.InsertMembershipOfPersonAsync(
            pharmacy,
            person,
            address,
            "Active",
            cancellationToken,
            $"Erasure Twice {person:N}");

        await StopMailpitAsync(cancellationToken);
        try
        {
            var erasure = await RequestAsync(support, person, cancellationToken);
            var erasureId = Guid.Parse(erasure.OriginalString.Split('/')[^1]);

            using (var again = await support.PostAsJsonAsync(Erasures, new { personId = person }, cancellationToken))
            {
                var body = await again.Content.ReadAsStringAsync(cancellationToken);
                again.StatusCode.ShouldBe(HttpStatusCode.OK, body);
                (await again.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken)).ShouldNotBeNull().Id.ShouldBe(erasureId);
            }

            var deadLetter = await database.ErasureConfirmationDeadLetterAsync(
                erasureId,
                DeadLetterTimeout,
                cancellationToken);

            await StartMailpitAsync(cancellationToken);
            await database.ReplayAsync(deadLetter, cancellationToken);
            await WaitUntilMailedAsync(support, erasure, cancellationToken);

            (await new Mailpit(aspire).CountToAsync(address, cancellationToken)).ShouldBe(
                1,
                "the second request mailed a second confirmation");
        }
        finally
        {
            await StartMailpitAsync(CancellationToken.None);
        }
    }

    private static async Task<Guid> RegisterAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(
            new Uri("/organisation/pharmacies", UriKind.Relative),
            new { name = $"Apotheke {Guid.CreateVersion7()}", jobFunction = "Pharmacist" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<Uri> RequestAsync(
        HttpClient support,
        Guid person,
        CancellationToken cancellationToken)
    {
        using var created = await support.PostAsJsonAsync(Erasures, new { personId = person }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(cancellationToken));
        return created.Headers.Location.ShouldNotBeNull();
    }

    /// <summary>Reads the erasure until its confirmation is mailed, for at most <see cref="MailedTimeout"/>; fails naming the last read.</summary>
    private static async Task WaitUntilMailedAsync(
        HttpClient support,
        Uri erasure,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            using var response = await support.GetAsync(erasure, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
            var read = await response.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken);
            if (read is { ConfirmationMailed: true }) return;

            if (TimeProvider.System.GetElapsedTime(started) >= MailedTimeout)
            {
                throw new TimeoutException($"The replayed confirmation was not mailed within {MailedTimeout.TotalSeconds:0} s: {body}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    /// <summary>Reads Organisation's dead letters until none holds the person's id, for at most <see cref="PurgeTimeout"/>; answers what was left at the last read.</summary>
    private async Task<List<string>> DeadLettersHoldingAfterAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var left = await database.DeadLettersHoldingAsync(person, cancellationToken);
            if (left.Count == 0 || TimeProvider.System.GetElapsedTime(started) >= PurgeTimeout) return left;

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    private async Task StopMailpitAsync(CancellationToken cancellationToken)
    {
        var stopped = await aspire.App.ResourceCommands.ExecuteCommandAsync(
            MailpitResource,
            KnownResourceCommands.StopCommand,
            cancellationToken);
        stopped.Success.ShouldBeTrue($"Mailpit did not stop: {stopped.Message}");
    }

    /// <summary>Starts Mailpit, unless it runs already, and waits until it is healthy.</summary>
    private async Task StartMailpitAsync(CancellationToken cancellationToken)
    {
        await aspire.App.ResourceCommands.ExecuteCommandAsync(
            MailpitResource,
            KnownResourceCommands.StartCommand,
            cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        await aspire.App.ResourceNotifications.WaitForResourceHealthyAsync(MailpitResource, timeout.Token);
    }

    private sealed record ErasureRead(
        Guid Id,
        bool ConfirmationMailed);
}
