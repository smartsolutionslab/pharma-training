using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #513, owner decision 2: while a person's erasure is pending, nothing new starts for them. An invitation to their
/// address in a pharmacy where they are or were a member answers 409 <c>organisation.erasure-pending</c>, and so does an
/// accept by the person themselves; a pharmacy they never belonged to may still invite the address. An invitation that
/// waits on the erasure's hold of its address is refused once the erasure is committed. The erased persons are fresh ids,
/// planted in Organisation's tables by hand. The class invites as <c>owner</c>, so it runs in that sender's collection.
/// </summary>
[Collection(InvitationSenders.Name)]
public class OrganisationErasurePendingTests(AspireFixture aspire)
{
    private const string ErasurePending = "organisation.erasure-pending";

    private static readonly Uri Pharmacies = new("/organisation/pharmacies", UriKind.Relative);
    private static readonly Uri Accept = new("/organisation/invitations/accept", UriKind.Relative);
    private static readonly TimeSpan BlockedWithin = TimeSpan.FromSeconds(10);

    private readonly OrganisationDatabase database = new(aspire);
    private readonly KeycloakAdmin keycloak = new(aspire);

    [Fact]
    public async Task Inviting_an_address_whose_erasure_is_pending_answers_409_erasure_pending()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var address = Address();
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        await database.InsertMembershipOfPersonAsync(pharmacy, person, address, "Ended", cancellationToken);
        await database.InsertPendingErasureAsync(person, await database.SubjectOfAsync("support"), cancellationToken);

        using var refused = await InviteAsync(owner, pharmacy, address, cancellationToken);

        await ShouldBeRefusedAsync(refused, HttpStatusCode.Conflict, ErasurePending, cancellationToken);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Ended"], "the refused invitation was saved");
        (await database.RecipientLastMailedAtAsync(address, cancellationToken)).ShouldBeNull("the refused invitation counted the address");
    }

    /// <summary>Guard: the refusal mirrors what the erasure revokes, so a pharmacy the person never belonged to may invite the address.</summary>
    [Fact]
    public async Task The_same_address_may_be_invited_in_a_pharmacy_the_person_never_belonged_to()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var address = Address();
        using var owner = await aspire.CreateHostClientAsync("owner");
        var theirs = await RegisterAsync(owner, cancellationToken);
        await database.InsertMembershipOfPersonAsync(theirs, person, address, "Ended", cancellationToken);
        await database.InsertPendingErasureAsync(person, await database.SubjectOfAsync("support"), cancellationToken);
        var elsewhere = await RegisterAsync(owner, cancellationToken);

        using var invited = await InviteAsync(owner, elsewhere, address, cancellationToken);

        invited.StatusCode.ShouldBe(HttpStatusCode.Created, await invited.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>
    /// The race the holds close (R11): an invitation of the address waits while an erasure holds that address, and once the
    /// erasure is committed it finds it and answers 409, rather than slipping an invitation in that the erasure never saw.
    /// </summary>
    [Fact]
    public async Task An_invitation_waiting_on_an_erasure_of_its_address_is_refused_once_that_erasure_is_committed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        var address = Address();
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        await database.InsertMembershipOfPersonAsync(pharmacy, person, address, "Ended", cancellationToken);
        var support = await database.SubjectOfAsync("support");

        bool blocked;
        Task<HttpResponseMessage> invitation;
        await using (var gate = await database.HoldErasureAddressAsync(address, cancellationToken))
        {
            invitation = InviteAsync(owner, pharmacy, address, cancellationToken);
            blocked = await database.TryWaitUntilBlockedAsync(gate, 1, BlockedWithin, cancellationToken);
            await database.InsertPendingErasureAsync(person, support, cancellationToken);
        }

        using var answered = await invitation;
        blocked.ShouldBeTrue($"the invitation never waited for the erasure's hold of its address; it answered {(int)answered.StatusCode}");
        await ShouldBeRefusedAsync(answered, HttpStatusCode.Conflict, ErasurePending, cancellationToken);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Ended"]);
    }

    /// <summary>
    /// An accept is the other way a membership of the person starts after the request, whichever address the invitation
    /// names, so a person whose erasure is pending cannot accept. A throwaway realm user keeps the pending erasure away
    /// from every other test's accounts.
    /// </summary>
    [Fact]
    public async Task Accepting_while_ones_own_erasure_is_pending_answers_409_erasure_pending()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = $"erasure-pending-{Guid.CreateVersion7():N}@example.com";
        var account = await keycloak.CreateUserAsync(name, emailVerified: true, cancellationToken);
        try
        {
            await keycloak.SetPasswordAsync(account, name, cancellationToken);
            // A new user carries the realm's default required actions, which refuse the password grant the test signs in with.
            await keycloak.RequireActionsAsync(account, [], cancellationToken);
            using var owner = await aspire.CreateHostClientAsync("owner");
            var pharmacy = await RegisterAsync(owner, cancellationToken);
            var token = Token();
            var invitation = await database.InsertInvitationAsync(pharmacy, name, HashOf(token), "Invited", cancellationToken);
            await database.InsertPendingErasureAsync(account, await database.SubjectOfAsync("support"), cancellationToken);
            using var invited = await aspire.CreateHostClientAsync(name);

            using var refused = await invited.PostAsJsonAsync(Accept, new { token }, cancellationToken);

            await ShouldBeRefusedAsync(refused, HttpStatusCode.Conflict, ErasurePending, cancellationToken);
            var stored = await database.MemberAsync(invitation, cancellationToken);
            stored.Status.ShouldBe("Invited");
            stored.Person.ShouldBeNull();
        }
        finally
        {
            await keycloak.DeleteUserAsync(account, CancellationToken.None);
        }
    }

    private static string Address() => $"erasure-pending-{Guid.CreateVersion7():N}@example.com";

    private static string Token() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<Guid> RegisterAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(Pharmacies, new { name = $"Apotheke {Guid.CreateVersion7()}", jobFunction = "Pharmacist" }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static Task<HttpResponseMessage> InviteAsync(HttpClient owner, Guid pharmacy, string address, CancellationToken cancellationToken) =>
        owner.PostAsJsonAsync(new Uri($"/organisation/pharmacies/{pharmacy}/invitations", UriKind.Relative), new { email = address, jobFunction = "Pta", role = "Employee" }, cancellationToken);

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(status, body);
        var problem = string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<Problem>(body, JsonSerializerOptions.Web);
        problem.ShouldNotBeNull($"{(int)response.StatusCode} without a body").Code.ShouldBe(code, $"{(int)response.StatusCode} with body: {body}");
    }

    private sealed record Problem(string Code);
}
