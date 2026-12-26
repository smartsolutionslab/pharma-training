using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #514: a second request for a person whose erasure is pending answers that erasure with 200 and creates nothing; once
/// its confirmation is handled, a new request creates a new erasure; the erasure log refuses a second pending erasure of
/// one person, which is what settles two requests at the same instant; and more than five erasures by one support
/// account within an hour mail the owner, naming the account and the latest erasure but no erased person.
/// </summary>
[Trait("Module", "Organisation")]
public class OrganisationErasureRequestTests(AspireFixture aspire)
{
    private const string OwnerAddress = "alerts@example.com";

    private static readonly Uri Erasures = new("/organisation/erasures", UriKind.Relative);
    private static readonly TimeSpan HandledTimeout = TimeSpan.FromSeconds(60);

    private readonly OrganisationDatabase database = new(aspire);
    private readonly KeycloakAdmin keycloak = new(aspire);

    [Fact]
    public async Task A_second_request_while_the_erasure_is_pending_answers_it_with_200()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var pending = await database.InsertPendingErasureAsync(
            person,
            await database.SubjectOfAsync("support"),
            cancellationToken);
        using var support = await aspire.CreateHostClientAsync("support");

        using var response = await support.PostAsJsonAsync(Erasures, new { personId = person }, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Headers.Location.ShouldBeNull("the pending erasure was not created by this request");
        IdOf(body).ShouldBe(pending);
        (await database.PendingErasuresOfAsync(person, cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// #539: the erasure holds its person until the account's step completes, so only then does a new request create a
    /// new erasure. An unknown person has no account, which counts as deleted, so the step follows the confirmation.
    /// </summary>
    [Fact]
    public async Task A_request_after_the_accounts_step_completed_creates_a_new_erasure()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // Organisation holds nothing of an unknown person, so its confirmation is handled at once as NoAddress.
        var person = Guid.CreateVersion7();
        using var support = await aspire.CreateHostClientAsync("support");
        var first = await CreatedAsync(support, person, cancellationToken);
        await WaitUntilAsync(
            support,
            first,
            read => read.Steps.Any(step => step.Module == "keycloak"),
            "its step keycloak recorded",
            cancellationToken);

        using var response = await support.PostAsJsonAsync(Erasures, new { personId = person }, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        var second = IdOf(body);
        second.ShouldNotBe(first);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe($"/organisation/erasures/{second}");
    }

    [Fact]
    public async Task The_erasure_log_refuses_a_second_pending_erasure_for_one_person()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var support = await database.SubjectOfAsync("support");
        await database.InsertPendingErasureAsync(person, support, cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(() => database.InsertPendingErasureAsync(
            person,
            support,
            cancellationToken));

        refused.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation, refused.MessageText);
    }

    [Fact]
    public async Task More_than_five_erasures_by_one_support_account_within_an_hour_mail_the_owner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var support = await aspire.CreateHostClientAsync("support");
        List<Guid> persons = [.. Enumerable.Range(0, 6).Select(_ => Guid.CreateVersion7())];
        var latest = Guid.Empty;
        foreach (var person in persons)
        {
            latest = await CreatedAsync(support, person, cancellationToken);
        }

        var alert = await new Mailpit(aspire, TimeSpan.FromSeconds(60)).MessageToContainingAsync(
            OwnerAddress,
            latest.ToString(),
            cancellationToken);

        alert.Subject.ShouldBe("PharmaTraining: ungewöhnlich viele Löschungen durch ein Support-Konto");
        alert.Text.ShouldContain((await database.SubjectOfAsync("support")).ToString());
        foreach (var person in persons)
        {
            alert.Text.ShouldNotContain(person.ToString(), Case.Insensitive, "the alert names an erased person");
        }
    }

    /// <summary>
    /// #514's review: with four erasures by one support account in the window, two of its requests at once must not both
    /// count five and stay silent. A support account of its own keeps the other tests' erasures out of its count.
    /// </summary>
    [Fact]
    public async Task Two_requests_at_once_past_the_threshold_still_mail_the_owner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = $"erasure-burst-{Guid.CreateVersion7():N}@example.com";
        var actor = await keycloak.CreateUserAsync(name, emailVerified: true, cancellationToken);
        try
        {
            await keycloak.SetPasswordAsync(actor, name, cancellationToken);
            // A new user carries the realm's default required actions, which refuse the password grant the test signs in with.
            await keycloak.RequireActionsAsync(actor, [], cancellationToken);
            await keycloak.GrantRealmRoleAsync(actor, "support", cancellationToken);
            for (var i = 0; i < 4; i++)
            {
                await database.InsertPendingErasureAsync(Guid.CreateVersion7(), actor, cancellationToken);
            }

            using var first = await aspire.CreateHostClientAsync(name);
            using var second = await aspire.CreateHostClientAsync(name);
            var both = await Task.WhenAll(
                CreatedAsync(first, Guid.CreateVersion7(), cancellationToken),
                CreatedAsync(second, Guid.CreateVersion7(), cancellationToken));

            var alert = await new Mailpit(aspire, TimeSpan.FromSeconds(60)).MessageToContainingAsync(
                OwnerAddress,
                actor.ToString(),
                cancellationToken);
            both.ShouldContain(
                erasure => alert.Text.Contains(erasure.ToString(), StringComparison.Ordinal),
                "the alert names neither of the two erasures");
        }
        finally
        {
            await keycloak.DeleteUserAsync(actor, CancellationToken.None);
        }
    }

    private static Guid IdOf(string body)
    {
        using var json = JsonDocument.Parse(body);
        json.RootElement.ValueKind.ShouldBe(JsonValueKind.Object, $"the POST answered no erasure: {body}");
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Requests the person's erasure and answers its id, read from the Location the 201 carries.</summary>
    private static async Task<Guid> CreatedAsync(
        HttpClient support,
        Guid person,
        CancellationToken cancellationToken)
    {
        using var created = await support.PostAsJsonAsync(Erasures, new { personId = person }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(cancellationToken));
        return Guid.Parse(created.Headers.Location.ShouldNotBeNull().OriginalString.Split('/')[^1]);
    }

    /// <summary>Reads the erasure until its confirmation is handled, for at most <see cref="HandledTimeout"/>; fails naming the last read.</summary>
    private static async Task WaitUntilAsync(
        HttpClient support,
        Guid erasure,
        Func<ErasureRead, bool> reached,
        string what,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            using var response = await support.GetAsync(
                new Uri($"/organisation/erasures/{erasure}", UriKind.Relative),
                cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
            var read = await response.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken);
            if (read is not null && reached(read)) return;

            if (TimeProvider.System.GetElapsedTime(started) >= HandledTimeout)
            {
                throw new TimeoutException($"Erasure {erasure} did not have {what} within {HandledTimeout.TotalSeconds:0} s: {body}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    private sealed record ErasureRead(
        Guid Id,
        DateTimeOffset? ConfirmationHandledAt,
        IReadOnlyList<ErasureStepRead> Steps);

    private sealed record ErasureStepRead(string Module);
}
