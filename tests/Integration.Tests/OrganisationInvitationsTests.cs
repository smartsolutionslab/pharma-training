using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A pharmacy's management invites an address, renews and revokes the invitation through the running application,
/// and the database backs the rules the aggregate checks: one invited-or-active row per address, one row per token hash.
/// </summary>
[Collection(InvitationSenders.Name)]
[Trait("Module", "Organisation")]
public partial class OrganisationInvitationsTests(AspireFixture aspire)
{
    private const string UniqueViolation = "23505";

    private static readonly Uri Pharmacies = new("/organisation/pharmacies", UriKind.Relative);

    private readonly OrganisationDatabase database = new(aspire);

    private readonly Mailpit mailpit = new(aspire);

    [Fact]
    public async Task The_database_refuses_a_second_open_invitation_of_one_address()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var otherPharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        await database.InsertInvitationAsync(pharmacy, address, Hash(), "Invited", cancellationToken);
        await database.InsertInvitationAsync(pharmacy, address, Hash(), "Revoked", cancellationToken);
        await database.InsertInvitationAsync(otherPharmacy, address, Hash(), "Invited", cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(
            () => database.InsertInvitationAsync(pharmacy, address, Hash(), "Invited", cancellationToken));

        refused.SqlState.ShouldBe(UniqueViolation);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(
            ["Invited", "Revoked"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task The_database_refuses_a_second_row_with_one_token_hash()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var hash = Hash();
        await database.InsertInvitationAsync(pharmacy, Invitee(), hash, "Invited", cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(
            () => database.InsertInvitationAsync(pharmacy, Invitee(), hash, "Invited", cancellationToken));

        refused.SqlState.ShouldBe(UniqueViolation);
    }

    [Fact]
    public async Task A_manager_invites_an_address_and_the_invitation_is_stored_as_invited()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();

        using var invited = await owner.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address, jobFunction = "Pka", role = "Manager" },
            cancellationToken);

        await ShouldAnswerAsync(invited, HttpStatusCode.Created, cancellationToken);
        var membership = await invited.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        invited.Headers.Location.ShouldBe(new Uri($"/organisation/pharmacies/{pharmacy}", UriKind.Relative));
        using var located = await owner.GetAsync(invited.Headers.Location, cancellationToken);
        await ShouldAnswerAsync(located, HttpStatusCode.OK, cancellationToken);
        var stored = await database.MembershipAsync(membership, cancellationToken);
        (stored.Status, stored.Role, stored.JobFunction).ShouldBe(("Invited", "Manager", "Pka"));
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Invited"]);
    }

    [Fact]
    public async Task An_address_already_invited_and_the_managers_own_address_are_refused_as_a_conflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        await InviteAsync(owner, pharmacy, address, cancellationToken);

        using var again = await owner.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address.ToUpperInvariant(), jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        using var own = await owner.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = await database.EmailOfAsync("owner"), jobFunction = "Pta", role = "Employee" },
            cancellationToken);

        await ShouldBeRefusedAsync(
            again,
            HttpStatusCode.Conflict,
            "organisation.already-member-or-invited",
            cancellationToken);
        await ShouldBeRefusedAsync(
            own,
            HttpStatusCode.Conflict,
            "organisation.already-member-or-invited",
            cancellationToken);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Invited"]);
    }

    [Fact]
    public async Task A_manager_renews_an_invitation_and_its_token_hash_is_replaced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        var (membership, _) = await InviteAsync(owner, pharmacy, address, cancellationToken);
        var before = await database.TokenHashesAsync(membership, cancellationToken);
        // Renew waits 10 minutes after the invitation's mail was requested; the invite was a moment ago (docs/adr/0004).
        await database.MoveInvitationRequestBackAsync(membership, TimeSpan.FromMinutes(10), cancellationToken);

        using var renewed = await owner.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);

        await ShouldAnswerAsync(renewed, HttpStatusCode.OK, cancellationToken);
        var second = TokenIn((await mailpit.MessagesToAsync(address, 2, cancellationToken))[1]);
        var after = await database.TokenHashesAsync(membership, cancellationToken);
        before.ShouldNotBeEmpty();
        after.ShouldNotBeEmpty();
        after.ShouldNotBe(before);
        after.ShouldBe([HashOf(second)]);
        (await database.MembershipAsync(membership, cancellationToken)).Status.ShouldBe("Invited");
    }

    [Fact]
    public async Task A_revoked_invitation_keeps_no_token_hash_cannot_be_renewed_and_frees_the_address()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        var (membership, _) = await InviteAsync(owner, pharmacy, address, cancellationToken);

        using var revoked = await owner.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);

        await ShouldAnswerAsync(revoked, HttpStatusCode.OK, cancellationToken);
        (await database.MembershipAsync(membership, cancellationToken)).Status.ShouldBe("Revoked");
        (await database.TokenHashesAsync(membership, cancellationToken)).ShouldBeEmpty();
        using var renewed = await owner.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
        await ShouldBeRefusedAsync(
            renewed,
            HttpStatusCode.NotFound,
            "organisation.no-open-invitation",
            cancellationToken);
        using var revokedAgain = await owner.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);
        await ShouldBeRefusedAsync(
            revokedAgain,
            HttpStatusCode.NotFound,
            "organisation.no-open-invitation",
            cancellationToken);
        // A revoke gives the address's recipient cooldown nothing back (#265): it is re-invited once 10 minutes have passed.
        await database.MoveRecipientMailBackAsync(address, TimeSpan.FromMinutes(10), cancellationToken);
        await InviteAsync(owner, pharmacy, address, cancellationToken, earlierMails: 1);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Revoked", "Invited"]);
    }

    [Fact]
    public async Task A_membership_that_is_no_open_invitation_of_the_pharmacy_is_not_found()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var otherPharmacy = await RegisterAsync(owner, cancellationToken);
        var (elsewhere, _) = await InviteAsync(owner, otherPharmacy, Invitee(), cancellationToken);
        var own = await MembershipOfAsync(owner, pharmacy, cancellationToken);
        List<Guid> notOpenHere = [Guid.CreateVersion7(), own, elsewhere];

        foreach (var membership in notOpenHere)
        {
            using var renewed = await owner.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
            using var revoked = await owner.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);

            await ShouldBeRefusedAsync(
                renewed,
                HttpStatusCode.NotFound,
                "organisation.no-open-invitation",
                cancellationToken);
            await ShouldBeRefusedAsync(
                revoked,
                HttpStatusCode.NotFound,
                "organisation.no-open-invitation",
                cancellationToken);
        }

        (await database.MembershipAsync(elsewhere, cancellationToken)).Status.ShouldBe("Invited");
        (await database.MembershipAsync(own, cancellationToken)).Status.ShouldBe("Active");
    }

    [Fact]
    public async Task An_employee_may_neither_invite_nor_renew_nor_revoke()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var employee = await aspire.CreateHostClientAsync("employee-a");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        await database.SeedMemberAsync(pharmacy, "employee-a", "Employee", "Pta", cancellationToken);
        var (membership, _) = await InviteAsync(owner, pharmacy, Invitee(), cancellationToken);
        var hashes = await database.TokenHashesAsync(membership, cancellationToken);
        var address = Invitee();

        using var invited = await employee.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address, jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        using var renewed = await employee.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
        using var revoked = await employee.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);

        await ShouldBeRefusedAsync(
            invited,
            HttpStatusCode.Forbidden,
            "organisation.capability-missing",
            cancellationToken);
        await ShouldBeRefusedAsync(
            renewed,
            HttpStatusCode.Forbidden,
            "organisation.capability-missing",
            cancellationToken);
        await ShouldBeRefusedAsync(
            revoked,
            HttpStatusCode.Forbidden,
            "organisation.capability-missing",
            cancellationToken);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBeEmpty();
        (await database.MembershipAsync(membership, cancellationToken)).Status.ShouldBe("Invited");
        (await database.TokenHashesAsync(membership, cancellationToken)).ShouldBe(hashes);
    }

    [Fact]
    public async Task Someone_who_is_no_member_is_told_the_pharmacy_does_not_exist()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var visitor = await aspire.CreateHostClientAsync("visitor");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var (membership, _) = await InviteAsync(owner, pharmacy, Invitee(), cancellationToken);

        using var invited = await visitor.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = Invitee(), jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        using var renewed = await visitor.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
        using var revoked = await visitor.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);

        await ShouldBeRefusedAsync(
            invited,
            HttpStatusCode.NotFound,
            "organisation.pharmacy-not-found",
            cancellationToken);
        await ShouldBeRefusedAsync(
            renewed,
            HttpStatusCode.NotFound,
            "organisation.pharmacy-not-found",
            cancellationToken);
        await ShouldBeRefusedAsync(
            revoked,
            HttpStatusCode.NotFound,
            "organisation.pharmacy-not-found",
            cancellationToken);
        (await database.MembershipAsync(membership, cancellationToken)).Status.ShouldBe("Invited");
    }

    [Fact]
    public async Task The_empty_pharmacy_id_is_an_invalid_argument()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var (membership, _) = await InviteAsync(owner, pharmacy, Invitee(), cancellationToken);

        using var invited = await owner.PostAsJsonAsync(
            InvitationsUri(Guid.Empty),
            new { email = Invitee(), jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        using var renewed = await owner.PostAsync(RenewUri(Guid.Empty, membership), content: null, cancellationToken);
        using var revoked = await owner.DeleteAsync(InvitationUri(Guid.Empty, membership), cancellationToken);

        await ShouldBeRefusedAsync(
            invited,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
        await ShouldBeRefusedAsync(
            renewed,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
        await ShouldBeRefusedAsync(
            revoked,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
    }

    [Fact]
    public async Task The_empty_membership_id_is_an_invalid_argument()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);

        using var renewed = await owner.PostAsync(RenewUri(pharmacy, Guid.Empty), content: null, cancellationToken);
        using var revoked = await owner.DeleteAsync(InvitationUri(pharmacy, Guid.Empty), cancellationToken);

        await ShouldBeRefusedAsync(
            renewed,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
        await ShouldBeRefusedAsync(
            revoked,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
    }

    [Theory]
    [InlineData("\"email\":\"kein-at\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"")]
    [InlineData("\"email\":\"invitee@example.com\",\"jobFunction\":\"Pta\",\"role\":42")]
    [InlineData("\"email\":\"invitee@example.com\",\"jobFunction\":42,\"role\":\"Employee\"")]
    public async Task The_empty_pharmacy_id_is_an_invalid_argument_whatever_the_invitation_gets_wrong(string fields)
    {
        // Renew and revoke refuse the empty id before anything else; invite must refuse it as they do.
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var body = new StringContent($"{{{fields}}}", Encoding.UTF8, "application/json");

        using var invited = await owner.PostAsync(InvitationsUri(Guid.Empty), body, cancellationToken);

        await ShouldBeRefusedAsync(
            invited,
            HttpStatusCode.BadRequest,
            "invalid-argument",
            cancellationToken);
    }

    [Fact]
    public async Task An_anonymous_caller_neither_invites_nor_renews_nor_revokes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var anonymous = aspire.CreateHostClient();
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var (membership, _) = await InviteAsync(owner, pharmacy, Invitee(), cancellationToken);

        using var invited = await anonymous.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = Invitee(), jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        using var renewed = await anonymous.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
        using var revoked = await anonymous.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);

        invited.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        renewed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        revoked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("\"email\":\"kein-at\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"   \",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a;b@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a,b@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"x@example.com,\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a[b]@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"\\\"evil\\\"<a@b.c>\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a(b)@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a<b@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a:b@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"a\\\\b@example.com\",\"jobFunction\":\"Pta\",\"role\":\"Employee\"", "organisation.invalid-email")]
    [InlineData("\"email\":\"invitee@example.com\",\"jobFunction\":\"Pta\",\"role\":42", "organisation.invalid-membership-role")]
    [InlineData("\"email\":\"invitee@example.com\",\"jobFunction\":42,\"role\":\"Employee\"", "organisation.invalid-job-function")]
    public async Task An_invitation_with_an_address_role_or_job_function_that_is_no_valid_one_is_the_callers_mistake(
        string fields,
        string code)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        using var body = new StringContent($"{{{fields}}}", Encoding.UTF8, "application/json");

        using var refused = await owner.PostAsync(InvitationsUri(pharmacy), body, cancellationToken);

        await ShouldBeRefusedAsync(refused, HttpStatusCode.BadRequest, code, cancellationToken);
    }

    [Fact]
    public async Task An_address_longer_than_254_characters_is_the_callers_mistake()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = $"{new string('a', 255 - "@example.com".Length)}@example.com";

        using var refused = await owner.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address, jobFunction = "Pta", role = "Employee" },
            cancellationToken);

        await ShouldBeRefusedAsync(refused, HttpStatusCode.BadRequest, "organisation.invalid-email", cancellationToken);
    }

    [Theory]
    [InlineData("\"email\":\"invitee@example.com\",\"jobFunction\":\"Pta\"")]
    [InlineData("\"email\":\"invitee@example.com\",\"role\":\"Employee\"")]
    public async Task An_invitation_without_a_role_or_job_function_is_refused_when_the_body_is_read(string fields)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        using var body = new StringContent($"{{{fields}}}", Encoding.UTF8, "application/json");

        using var refused = await owner.PostAsync(InvitationsUri(pharmacy), body, cancellationToken);

        refused.StatusCode.ShouldBe(
            HttpStatusCode.BadRequest,
            await refused.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>
    /// Both invitations load the pharmacy before either commits, so both pass its own check; the first then holds the
    /// address's recipient row until it commits (#375), and the second, which waited for it, finds the address mailed
    /// within its cooldown and is told so (429 organisation.recipient-mailed-recently), never 409 already-exists.
    /// </summary>
    [Fact]
    public async Task Of_two_invitations_of_one_address_at_once_one_is_stored_and_the_other_is_told_the_address_was_mailed_recently()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();

        HttpResponseMessage[] responses;
        await using (var gate = await database.LockPharmacyAsync(pharmacy, cancellationToken))
        {
            var first = owner.PostAsJsonAsync(
                InvitationsUri(pharmacy),
                new { email = address, jobFunction = "Pta", role = "Employee" },
                cancellationToken);
            var second = owner.PostAsJsonAsync(
                InvitationsUri(pharmacy),
                new { email = address, jobFunction = "Pka", role = "Employee" },
                cancellationToken);
            await database.WaitUntilBlockedAsync(gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(first, second);
        }

        try
        {
            var described = await DescribeAsync(responses, cancellationToken);
            responses.Select(response => response.StatusCode).ShouldBe(
                [HttpStatusCode.Created, HttpStatusCode.TooManyRequests],
                ignoreOrder: true,
                described);
            var lost = responses.Single(response => response.StatusCode == HttpStatusCode.TooManyRequests);
            (await CodeOfAsync(lost, cancellationToken)).ShouldBe("organisation.recipient-mailed-recently", described);
            (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBe(["Invited"]);
            (await mailpit.MessagesToAsync(
                address,
                1,
                cancellationToken)).ShouldHaveSingleItem("the invitation that lost must send no mail");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// A deadlock inside Wolverine's envelope transaction, from a handler that publishes. Inviting stores the mail request
    /// in the service's durable inbox as it publishes, in a transaction Wolverine opens then, and saves the invitation
    /// in that same transaction afterwards. The gate holds the pharmacy's row, so the invitation waits for it while
    /// already holding its envelope's row; the gate then asks for the inbox, which waits for the invitation. The
    /// invitation has waited longest, so PostgreSQL's deadlock check, deadlock_timeout after it started to wait, ends it:
    /// its save fails with 40P01, which <c>TryCommitAsync</c> answers as a lost race to a deadlock, organisation.concurrent-save. The envelope rolls back with it,
    /// so the invitation is not stored and no mail goes out.
    /// </summary>
    [Fact]
    public async Task An_invitation_whose_save_deadlocks_after_it_published_its_mail_request_is_told_to_try_again_and_mails_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        var deadlocksBefore = await database.SettledDeadlocksAsync(cancellationToken);

        HttpResponseMessage invited;
        await using (var gate = await database.LockPharmacyAsync(pharmacy, cancellationToken))
        {
            var invitation = owner.PostAsJsonAsync(
                InvitationsUri(pharmacy),
                new { email = address, jobFunction = "Pta", role = "Employee" },
                cancellationToken);
            await database.WaitUntilBlockedAsync(gate, 1, cancellationToken);
            (await database.WaitersHoldingIncomingEnvelopesAsync(gate, cancellationToken)).ShouldBe(
                1,
                "the invitation must have stored its mail request before it waited for the pharmacy");
            await gate.LockIncomingEnvelopesAsync(cancellationToken);
            invited = await invitation;
        }

        using (invited)
        {
            var body = await invited.Content.ReadAsStringAsync(cancellationToken);
            invited.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
            (await CodeOfAsync(invited, cancellationToken)).ShouldBe("organisation.concurrent-save", body);
        }

        await database.ShouldHaveDeadlockedSinceAsync(deadlocksBefore, cancellationToken);
        (await database.StatusesOfAsync(pharmacy, address, cancellationToken)).ShouldBeEmpty();
        (await database.MailRequestsOfPharmacyAsync(pharmacy, cancellationToken)).ShouldBe(
            0,
            "the mail request rolled back with the invitation that lost, so no mail can go out");

        // The same invitation again, with nothing in its way: stored with its one mail request, which the count finds.
        await InviteAsync(owner, pharmacy, address, cancellationToken);
        (await database.MailRequestsOfPharmacyAsync(pharmacy, cancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task Of_renewing_and_revoking_one_invitation_at_once_one_succeeds_and_the_other_is_told_the_pharmacy_changed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var (membership, _) = await InviteAsync(owner, pharmacy, Invitee(), cancellationToken);
        // Renew waits 10 minutes after the invitation's mail was requested; the invite was a moment ago (docs/adr/0004).
        await database.MoveInvitationRequestBackAsync(membership, TimeSpan.FromMinutes(10), cancellationToken);

        HttpResponseMessage[] responses;
        await using (var gate = await database.LockPharmacyAsync(pharmacy, cancellationToken))
        {
            var renew = owner.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);
            var revoke = owner.DeleteAsync(InvitationUri(pharmacy, membership), cancellationToken);
            await database.WaitUntilBlockedAsync(gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(renew, revoke);
        }

        try
        {
            var described = await DescribeAsync(responses, cancellationToken);
            responses.Select(response => response.StatusCode).ShouldBe(
                [HttpStatusCode.OK, HttpStatusCode.Conflict],
                ignoreOrder: true,
                described);
            var lost = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            await ShouldBeRefusedAsync(
                lost,
                HttpStatusCode.Conflict,
                "organisation.pharmacy-changed",
                cancellationToken);
            var stored = await database.MembershipAsync(membership, cancellationToken);
            stored.Status.ShouldBe(responses[0].StatusCode == HttpStatusCode.OK ? "Invited" : "Revoked");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task An_invitation_sends_one_mail_whose_link_carries_the_token_the_row_keeps_the_hash_of()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();

        var (membership, _) = await InviteAsync(owner, pharmacy, address, cancellationToken);

        var mail = (await mailpit.MessagesToAsync(address, 1, cancellationToken)).ShouldHaveSingleItem();
        mail.To.ShouldBe([address]);
        mail.Subject.ShouldStartWith("Einladung zu Apotheke ", Case.Sensitive);
        var token = TokenIn(mail);
        (await database.TokenHashesAsync(membership, cancellationToken)).ShouldBe([HashOf(token)]);
    }

    [Fact]
    public async Task A_renewal_sends_a_second_mail_whose_token_replaced_the_first()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        var (membership, _) = await InviteAsync(owner, pharmacy, address, cancellationToken);
        var first = TokenIn((await mailpit.MessagesToAsync(address, 1, cancellationToken)).ShouldHaveSingleItem());
        // Renew waits 10 minutes after the invitation's mail was requested; the invite was a moment ago (docs/adr/0004).
        await database.MoveInvitationRequestBackAsync(membership, TimeSpan.FromMinutes(10), cancellationToken);

        using var renewed = await owner.PostAsync(RenewUri(pharmacy, membership), content: null, cancellationToken);

        await ShouldAnswerAsync(renewed, HttpStatusCode.OK, cancellationToken);
        var mails = await mailpit.MessagesToAsync(address, 2, cancellationToken);
        mails.Count.ShouldBe(2);
        var second = TokenIn(mails[1]);
        second.ShouldNotBe(first);
        (await database.TokenHashesAsync(membership, cancellationToken)).ShouldBe([HashOf(second)]);
    }

    [Fact]
    public async Task The_mail_request_goes_through_the_services_local_queue_and_holds_only_ids()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var owner = await aspire.CreateHostClientAsync("owner");
        var pharmacy = await RegisterAsync(owner, cancellationToken);
        var address = Invitee();
        using var invited = await owner.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address, jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        await ShouldAnswerAsync(invited, HttpStatusCode.Created, cancellationToken);
        var membership = await invited.Content.ReadFromJsonAsync<Guid>(cancellationToken);

        var envelope = await database.MailRequestEnvelopeAsync(membership, cancellationToken);

        envelope.ReceivedAt.ShouldStartWith(
            "local://",
            Case.Sensitive,
            $"the mail request was not routed to the service's local queue: {envelope.ReceivedAt}");
        using var body = JsonDocument.Parse(envelope.Body);
        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["membershipId", "metadata", "pharmacyId"],
            ignoreOrder: true,
            envelope.Body);
        body.RootElement.GetProperty("membershipId").GetGuid().ShouldBe(membership);
        body.RootElement.GetProperty("pharmacyId").GetGuid().ShouldBe(pharmacy);
        envelope.Body.ShouldNotContain(address, Case.Insensitive);
        envelope.Body.ShouldNotContain("token", Case.Insensitive);
    }

    /// <summary>A fresh address per test, so no test sees another's invitation or mail.</summary>
    private static string Invitee() => $"invitee-{Guid.CreateVersion7()}@example.com";

    /// <summary>A token hash as the domain stores one: 64 lower-case hex characters.</summary>
    private static string Hash() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static Uri InvitationsUri(Guid pharmacy) => new(
        $"/organisation/pharmacies/{pharmacy}/invitations",
        UriKind.Relative);

    private static Uri InvitationUri(
        Guid pharmacy,
        Guid membership) => new($"/organisation/pharmacies/{pharmacy}/invitations/{membership}", UriKind.Relative);

    private static Uri RenewUri(
        Guid pharmacy,
        Guid membership) => new(
            $"/organisation/pharmacies/{pharmacy}/invitations/{membership}/renew",
            UriKind.Relative);

    /// <summary>
    /// Invites the address as an employee through the API, waits until its mail has arrived, and answers the new
    /// membership's id and the mail's token. Writing the link's hash and sending the mail may come after the 201 and
    /// write the pharmacy, so a test that acts on the pharmacy next waits for it, or the write would race its own.
    /// <paramref name="earlierMails"/> is the number of mails the address already got, so the wait is for a new one.
    /// </summary>
    private async Task<(Guid Membership, string Token)> InviteAsync(
        HttpClient client,
        Guid pharmacy,
        string address,
        CancellationToken cancellationToken,
        int earlierMails = 0)
    {
        using var invited = await client.PostAsJsonAsync(
            InvitationsUri(pharmacy),
            new { email = address, jobFunction = "Pta", role = "Employee" },
            cancellationToken);
        await ShouldAnswerAsync(invited, HttpStatusCode.Created, cancellationToken);
        var membership = await invited.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        var mails = await mailpit.MessagesToAsync(address, earlierMails + 1, cancellationToken);
        mails.Count.ShouldBe(earlierMails + 1, $"the invitation of {address} sent more than one mail");
        return (membership, TokenIn(mails[^1]));
    }

    private static async Task<Guid> MembershipOfAsync(
        HttpClient client,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        var read = await client.GetFromJsonAsync<MyPharmacy>(
            new Uri($"/organisation/pharmacies/{pharmacy}", UriKind.Relative),
            cancellationToken);
        return read!.MembershipId;
    }

    private static async Task ShouldAnswerAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        CancellationToken cancellationToken) =>
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(cancellationToken));

    private static async Task ShouldBeRefusedAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(status, body);
        (await CodeOfAsync(response, cancellationToken)).ShouldBe(
            code,
            $"{(int)response.StatusCode} with body: {body}");
    }

    private static async Task<string?> CodeOfAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<Problem>(
            body,
            JsonSerializerOptions.Web)?.Code;
    }

    private static async Task<string> DescribeAsync(
        HttpResponseMessage[] responses,
        CancellationToken cancellationToken)
    {
        List<string> answers = [];
        foreach (var response in responses)
        {
            answers.Add($"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }

        return string.Join(" | ", answers);
    }

    /// <summary>The SHA-256 of the token in lower-case hex, as the row keeps it.</summary>
    private static string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The token from the mail's link, which leads to the web app's accept page with the token in the fragment.</summary>
    private string TokenIn(Mailpit.CaughtMail mail)
    {
        var accept = $"{aspire.App.GetEndpoint("web", "http").AbsoluteUri.TrimEnd('/')}/invitations/accept#token=";
        var line = mail.Text.ReplaceLineEndings("\n").Split('\n').Select(candidate => candidate.Trim()).SingleOrDefault(candidate => candidate.Contains(
            "#token=",
            StringComparison.Ordinal));
        line.ShouldNotBeNull($"the mail holds no link with a token: {mail.Text}");
        line.ShouldStartWith(accept, Case.Sensitive);
        var match = LinkToken().Match(line);
        match.Success.ShouldBeTrue($"the link's token is not 43 URL-safe characters: {line}");
        return match.Groups["token"].Value;
    }

    [GeneratedRegex("#token=(?<token>[A-Za-z0-9_-]{43})$")]
    private static partial Regex LinkToken();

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

    private sealed record MyPharmacy(
        Guid Id,
        Guid MembershipId);

    private sealed record Problem(string? Code);
}
