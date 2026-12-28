using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #513's review: the erasure's advisory locks of a person and an address are waited for at most the lock timeout, and
/// a wait past it answers the retryable 409 <c>organisation.concurrent-save</c>, not a 500; and an accept that waited for
/// its person checks the invitation's expiry at the instant it goes on, not at the instant it began to wait. The test
/// holds the locks itself, as an erasure request would. Throwaway realm users keep the holds away from every other
/// test's accounts. The class invites as <c>owner</c>, so it runs in that sender's collection.
/// </summary>
[Collection(InvitationSenders.Name)]
[Trait("Module", "Organisation")]
public class OrganisationErasureHoldTests(AspireFixture aspire)
{
    private const string ConcurrentSave = "organisation.concurrent-save";

    private static readonly Uri Pharmacies = new("/organisation/pharmacies", UriKind.Relative);
    private static readonly Uri Accept = new("/organisation/invitations/accept", UriKind.Relative);
    private static readonly TimeSpan BlockedWithin = TimeSpan.FromSeconds(10);

    // Well past the module's 5 s lock timeout, well short of the HTTP client's own.
    private static readonly TimeSpan AnsweredWithin = TimeSpan.FromSeconds(30);

    private readonly OrganisationDatabase database = new(aspire);
    private readonly KeycloakAdmin keycloak = new(aspire);

    [Fact]
    public async Task An_invitation_held_past_the_lock_timeout_answers_409_concurrent_save_and_saves_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = $"erasure-hold-{Guid.CreateVersion7():N}@example.com";
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);

        HttpResponseMessage answered;
        await using (var gate = await database.HoldErasureAddressAsync(address, cancellationToken))
        {
            var invitation = InviteAsync(owner, pharmacy, address, cancellationToken);
            await database.WaitUntilBlockedAsync(gate, 1, BlockedWithin, cancellationToken);
            answered = await AnsweredWhileHeldAsync(invitation, "the invitation");
        }

        using (answered)
        {
            await ShouldBeRefusedAsync(answered, HttpStatusCode.Conflict, ConcurrentSave, cancellationToken);
        }

        (await database.StatusesOfAsync(
            pharmacy,
            address,
            cancellationToken)).ShouldBeEmpty("the refused invitation was saved");
        (await database.RecipientLastMailedAtAsync(
            address,
            cancellationToken)).ShouldBeNull("the refused invitation counted the address");
    }

    [Fact]
    public async Task An_accept_held_past_the_lock_timeout_answers_409_concurrent_save_and_starts_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await WithThrowawayUserAsync(async (account, name, invited) =>
        {
            using var owner = await aspire.CreateHostClientAsync("owner");
            var pharmacy = await RegisterAsync(owner, cancellationToken);
            var token = Token();
            var invitation = await database.InsertInvitationAsync(
                pharmacy,
                name,
                HashOf(token),
                "Invited",
                cancellationToken);

            HttpResponseMessage answered;
            await using (var gate = await database.HoldErasurePersonAsync(account, cancellationToken))
            {
                var accept = invited.PostAsJsonAsync(Accept, new { token }, cancellationToken);
                await database.WaitUntilBlockedAsync(gate, 1, BlockedWithin, cancellationToken);
                answered = await AnsweredWhileHeldAsync(accept, "the accept");
            }

            using (answered)
            {
                await ShouldBeRefusedAsync(answered, HttpStatusCode.Conflict, ConcurrentSave, cancellationToken);
            }

            var stored = await database.MemberAsync(invitation, cancellationToken);
            stored.Status.ShouldBe("Invited");
            stored.Person.ShouldBeNull();
        }, cancellationToken);
    }

    /// <summary>
    /// The database's <c>now()</c> is the start of the transaction, which the hold begins before it waits; an accept that
    /// waited past the expiry must still find the invitation expired, and must not start a membership back-dated to then.
    /// </summary>
    [Fact]
    public async Task An_accept_that_waited_for_its_person_past_the_expiry_answers_expired()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await WithThrowawayUserAsync(async (account, name, invited) =>
        {
            using var owner = await aspire.CreateHostClientAsync("owner");
            var pharmacy = await RegisterAsync(owner, cancellationToken);
            var token = Token();
            var expiresAt = (await database.NowAsync(cancellationToken)).AddSeconds(2);
            var invitation = await database.InsertInvitationAsync(
                pharmacy,
                name,
                HashOf(token),
                "Invited",
                cancellationToken,
                expiresAt);

            Task<HttpResponseMessage> accept;
            await using (var gate = await database.HoldErasurePersonAsync(account, cancellationToken))
            {
                accept = invited.PostAsJsonAsync(Accept, new { token }, cancellationToken);
                await database.WaitUntilBlockedAsync(gate, 1, BlockedWithin, cancellationToken);
                while (await database.NowAsync(cancellationToken) <= expiresAt.AddMilliseconds(200))
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
                }
            }

            using var answered = await accept;
            await ShouldBeRefusedAsync(
                answered,
                HttpStatusCode.Gone,
                "organisation.invitation-expired",
                cancellationToken);
            var stored = await database.MemberAsync(invitation, cancellationToken);
            stored.Status.ShouldBe("Invited");
            stored.Person.ShouldBeNull();
        }, cancellationToken);
    }

    /// <summary>The request's answer while the test still holds its lock; failing the test when it keeps waiting, unbounded.</summary>
    private static async Task<HttpResponseMessage> AnsweredWhileHeldAsync(
        Task<HttpResponseMessage> request,
        string what)
    {
        var finished = await Task.WhenAny(request, Task.Delay(AnsweredWithin, TestContext.Current.CancellationToken));
        (finished == request).ShouldBeTrue($"{what} still waited for the held lock after {AnsweredWithin.TotalSeconds} s: the wait is unbounded");
        return await request;
    }

    /// <summary>Runs the body as a fresh, verified realm user, signed in, and deletes the user afterwards.</summary>
    private async Task WithThrowawayUserAsync(
        Func<Guid, string, HttpClient, Task> body,
        CancellationToken cancellationToken)
    {
        var name = $"erasure-hold-{Guid.CreateVersion7():N}@example.com";
        var account = await keycloak.CreateUserAsync(name, emailVerified: true, cancellationToken);
        try
        {
            await keycloak.SetPasswordAsync(account, name, cancellationToken);
            // A new user carries the realm's default required actions, which refuse the password grant the test signs in with.
            await keycloak.RequireActionsAsync(account, [], cancellationToken);
            using var invited = await aspire.CreateHostClientAsync(name);
            await body(account, name, invited);
        }
        finally
        {
            await keycloak.DeleteUserAsync(account, CancellationToken.None);
        }
    }

    private static string Token() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<Guid> RegisterAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(
            Pharmacies,
            new { name = $"Apotheke {Guid.CreateVersion7()}", jobFunction = "Pharmacist" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static Task<HttpResponseMessage> InviteAsync(
        HttpClient owner,
        Guid pharmacy,
        string address,
        CancellationToken cancellationToken) =>
        owner.PostAsJsonAsync(
            new Uri($"/organisation/pharmacies/{pharmacy}/invitations", UriKind.Relative),
            new { email = address, jobFunction = "Pta", role = "Employee" },
            cancellationToken);

    private static async Task ShouldBeRefusedAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(status, body);
        var problem = string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<Problem>(
            body,
            JsonSerializerOptions.Web);
        problem.ShouldNotBeNull($"{(int)response.StatusCode} without a body").Code.ShouldBe(
            code,
            $"{(int)response.StatusCode} with body: {body}");
    }

    private sealed record Problem(string Code);
}
