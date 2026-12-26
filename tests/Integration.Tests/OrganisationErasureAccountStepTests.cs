using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #559, owner decision (a): an erasure of a staff account leaves its step <c>keycloak</c> open (ADR 0041). Once an
/// administrator has removed the account by hand, support records the step with
/// <c>POST /organisation/erasures/{id}/steps/keycloak</c>, behind the policy organisation.erase-persons. It is recorded
/// only when Keycloak has no account for the person any more, it forgets the person (a new request then creates a new
/// erasure), and recording it again changes nothing. A manager or a user without the role is forbidden, an anonymous
/// caller unauthorized.
/// </summary>
[Trait("Module", "Organisation")]
public class OrganisationErasureAccountStepTests(AspireFixture aspire)
{
    private static readonly Uri Erasures = new("/organisation/erasures", UriKind.Relative);
    private static readonly TimeSpan ForgottenWithin = TimeSpan.FromSeconds(60);

    private readonly KeycloakAdmin keycloak = new(aspire);

    [Fact]
    public async Task Support_records_the_keycloak_step_only_once_the_staff_account_is_gone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = $"erasure-step-{Guid.CreateVersion7():N}@example.com";
        var account = await keycloak.CreateUserAsync(name, emailVerified: true, cancellationToken);
        try
        {
            await keycloak.GrantRealmRoleAsync(account, "editor", cancellationToken);
            using var support = await aspire.CreateHostClientAsync("support");
            using var requested = await support.PostAsJsonAsync(
                Erasures,
                new { personId = account },
                cancellationToken);
            requested.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await requested.Content.ReadAsStringAsync(cancellationToken));
            var erasure = (await requested.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken)).ShouldNotBeNull().Id;
            var handled = await WaitUntilHandledAsync(support, erasure, cancellationToken);
            handled.Steps.Select(step => step.Module).ShouldNotContain(
                "keycloak",
                "a staff account's step stays open (ADR 0041)");

            using var whileItExists = await support.PostAsync(StepOf(erasure), content: null, cancellationToken);

            await ShouldBeRefusedAsync(
                whileItExists,
                HttpStatusCode.Conflict,
                "organisation.erasure-account-exists",
                cancellationToken);
            (await ReadAsync(
                support,
                erasure,
                cancellationToken)).Steps.Select(step => step.Module).ShouldNotContain("keycloak");

            // The administrator removes the account by hand (README runbook, item 8).
            await keycloak.DeleteUserAsync(account, cancellationToken);

            using var recorded = await support.PostAsync(StepOf(erasure), content: null, cancellationToken);
            using var again = await support.PostAsync(StepOf(erasure), content: null, cancellationToken);
            using var anew = await support.PostAsJsonAsync(Erasures, new { personId = account }, cancellationToken);

            recorded.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await recorded.Content.ReadAsStringAsync(cancellationToken));
            var read = (await recorded.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken)).ShouldNotBeNull();
            read.Id.ShouldBe(erasure);
            read.Steps.Select(step => step.Module).ShouldContain("keycloak");
            again.StatusCode.ShouldBe(HttpStatusCode.OK, "recording the step again changes nothing");
            var stepAt = read.Steps.Single(step => step.Module == "keycloak").CompletedAt;
            (await again.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken)).ShouldNotBeNull()
                .Steps.Single(step => step.Module == "keycloak").CompletedAt.ShouldBe(stepAt);
            anew.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                "the erasure forgot the person, so a new request logs a new erasure");
        }
        finally
        {
            await keycloak.DeleteUserAsync(account, CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_unknown_erasure_answers_404()
    {
        using var support = await aspire.CreateHostClientAsync("support");

        using var response = await support.PostAsync(
            StepOf(Guid.CreateVersion7()),
            content: null,
            TestContext.Current.CancellationToken);

        await ShouldBeRefusedAsync(
            response,
            HttpStatusCode.NotFound,
            "organisation.erasure-not-found",
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("developer")]
    [InlineData("visitor")]
    public async Task A_signed_in_user_without_the_support_role_may_not_record_the_step(string user)
    {
        using var client = await aspire.CreateHostClientAsync(user);

        using var response = await client.PostAsync(
            StepOf(Guid.CreateVersion7()),
            content: null,
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_anonymous_caller_may_not_record_the_step()
    {
        using var client = aspire.CreateHostClient();

        using var response = await client.PostAsync(
            StepOf(Guid.CreateVersion7()),
            content: null,
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Uri StepOf(Guid erasure) => new(
        $"/organisation/erasures/{erasure}/steps/keycloak",
        UriKind.Relative);

    private static async Task<ErasureRead> ReadAsync(
        HttpClient support,
        Guid erasure,
        CancellationToken cancellationToken)
    {
        using var response = await support.GetAsync(
            new Uri($"/organisation/erasures/{erasure}", UriKind.Relative),
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        return (await response.Content.ReadFromJsonAsync<ErasureRead>(cancellationToken)).ShouldNotBeNull();
    }

    /// <summary>Reads the erasure until its confirmation is handled and every step but keycloak can have been recorded.</summary>
    private static async Task<ErasureRead> WaitUntilHandledAsync(
        HttpClient support,
        Guid erasure,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var read = await ReadAsync(support, erasure, cancellationToken);
            if (read.ConfirmationHandledAt is not null && read.Steps.Any(step => step.Module == "organisation"))
            {
                return read;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= ForgottenWithin)
            {
                throw new TimeoutException($"Erasure {erasure} was not handled within {ForgottenWithin.TotalSeconds:0} s.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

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

    private sealed record ErasureRead(
        Guid Id,
        DateTimeOffset? ConfirmationHandledAt,
        IReadOnlyList<ErasureStepRead> Steps);

    private sealed record ErasureStepRead(
        string Module,
        DateTimeOffset CompletedAt);
}
