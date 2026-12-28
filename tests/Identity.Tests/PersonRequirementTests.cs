using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;

namespace SmartSolutionsLab.PharmaTraining.Identity.Tests;

/// <summary>
/// A module's group that requires a person, as every module's group does: a token that names none is refused with 403
/// and the module's code before the endpoint binds its parameters, so a caller type bound from the token never sees it.
/// </summary>
public class PersonRequirementTests
{
    /// <summary>A service account's token, as Keycloak issues it: its user's name, and the client it stands for.</summary>
    private static readonly string AnApplicationsClaims =
        $"sub={Guid.CreateVersion7()};preferred_username=service-account-billing-sync;client_id=billing-sync";

    [Fact]
    public async Task A_token_naming_a_person_reaches_the_endpoint_with_its_caller()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var person = Guid.CreateVersion7();
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, $"sub={person}");

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<Guid>(cancellationToken)).ShouldBe(person);
    }

    [Fact]
    public async Task A_token_naming_no_person_is_refused_with_the_modules_code_before_the_caller_is_bound()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, "name=developer");

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("orders.identity-incomplete");
        problem.RootElement.GetProperty("status").GetInt32().ShouldBe(403);
    }

    [Fact]
    public async Task A_token_whose_subject_is_no_guid_is_refused_like_one_without_a_subject()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, "sub=developer");

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_caller_without_a_token_is_challenged_as_before()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, null);

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_refusal_for_another_reason_keeps_its_own_answer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, $"sub={Guid.CreateVersion7()}");

        using var response = await client.GetAsync(new Uri("/orders/managed", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(cancellationToken)).ShouldNotContain("identity-incomplete");
    }

    [Fact]
    public async Task A_person_whose_token_does_not_meet_the_default_policy_is_refused_and_not_as_incomplete()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken, RequireTheApiAudienceByDefault);
        using var client = Client(app, $"sub={Guid.CreateVersion7()}");

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(cancellationToken)).ShouldNotContain("identity-incomplete");
    }

    [Fact]
    public async Task The_default_policy_is_the_one_a_policy_provider_of_the_projects_own_answers()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(
            cancellationToken,
            services => services.AddSingleton<IAuthorizationPolicyProvider, ApiAudienceByDefault>());
        using var otherAudience = Client(app, $"sub={Guid.CreateVersion7()}");
        using var apiAudience = Client(app, $"sub={Guid.CreateVersion7()};aud=api");
        var mine = new Uri("/orders/mine", UriKind.Relative);

        using var refused = await otherAudience.GetAsync(mine, cancellationToken);
        using var admitted = await apiAudience.GetAsync(mine, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        admitted.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_named_policy_is_required_beside_the_default_policy_and_not_instead_of_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken, RequireTheApiAudienceByDefault);
        using var defaultOnly = Client(app, $"sub={Guid.CreateVersion7()};aud=api");
        using var namedOnly = Client(app, $"sub={Guid.CreateVersion7()};department=finance");
        using var both = Client(app, $"sub={Guid.CreateVersion7()};aud=api;department=finance");
        var approved = new Uri("/orders/approved", UriKind.Relative);

        using var withoutNamed = await defaultOnly.GetAsync(approved, cancellationToken);
        using var withoutDefault = await namedOnly.GetAsync(approved, cancellationToken);
        using var withBoth = await both.GetAsync(approved, cancellationToken);

        withoutNamed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        withoutDefault.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        withBoth.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_stricter_default_policy_leaves_the_other_answers_as_they_are()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken, RequireTheApiAudienceByDefault);
        using var anonymous = Client(app, null);
        using var nobody = Client(app, "aud=api");
        var mine = new Uri("/orders/mine", UriKind.Relative);

        using var open = await anonymous.GetAsync(new Uri("/orders/open", UriKind.Relative), cancellationToken);
        using var challenged = await anonymous.GetAsync(mine, cancellationToken);
        using var incomplete = await nobody.GetAsync(mine, cancellationToken);

        open.StatusCode.ShouldBe(HttpStatusCode.OK);
        challenged.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        incomplete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var problem = JsonDocument.Parse(await incomplete.Content.ReadAsStringAsync(cancellationToken));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("orders.identity-incomplete");
    }

    [Fact]
    public async Task An_applications_own_token_is_refused_with_the_modules_code_where_a_person_is_required()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var client = Client(app, AnApplicationsClaims);

        using var response = await client.GetAsync(new Uri("/orders/mine", UriKind.Relative), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("orders.identity-incomplete");
        problem.RootElement.GetProperty("title").GetString()!.ShouldContain("application");
    }

    [Fact]
    public async Task An_endpoint_that_allows_applications_admits_an_application_and_a_person()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var application = Client(app, AnApplicationsClaims);
        using var person = Client(app, $"sub={Guid.CreateVersion7()}");
        var sync = new Uri("/orders/sync", UriKind.Relative);

        using var forTheApplication = await application.GetAsync(sync, cancellationToken);
        using var forThePerson = await person.GetAsync(sync, cancellationToken);

        forTheApplication.StatusCode.ShouldBe(HttpStatusCode.OK);
        forThePerson.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_endpoint_that_allows_applications_refuses_a_token_that_is_neither_ones_nor_a_persons()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var nobody = Client(app, "name=developer");
        using var anonymous = Client(app, null);
        var sync = new Uri("/orders/sync", UriKind.Relative);

        using var refused = await nobody.GetAsync(sync, cancellationToken);
        using var challenged = await anonymous.GetAsync(sync, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        challenged.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_application_an_endpoint_allows_still_has_to_meet_the_default_policy_and_the_named_one()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken, RequireTheApiAudienceByDefault);
        using var defaultOnly = Client(app, $"{AnApplicationsClaims};aud=api");
        using var namedOnly = Client(app, $"{AnApplicationsClaims};department=finance");
        using var both = Client(app, $"{AnApplicationsClaims};aud=api;department=finance");
        var approved = new Uri("/orders/sync/approved", UriKind.Relative);

        using var withoutNamed = await defaultOnly.GetAsync(approved, cancellationToken);
        using var withoutDefault = await namedOnly.GetAsync(approved, cancellationToken);
        using var withBoth = await both.GetAsync(approved, cancellationToken);

        withoutNamed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        withoutDefault.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        withBoth.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_application_is_refused_where_a_policy_would_admit_it_but_the_endpoint_does_not_say_so()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(cancellationToken);
        using var application = Client(app, AnApplicationsClaims);
        using var person = Client(app, $"sub={Guid.CreateVersion7()}");
        var unsaid = new Uri("/orders/unsaid", UriKind.Relative);

        using var forTheApplication = await application.GetAsync(unsaid, cancellationToken);
        using var forThePerson = await person.GetAsync(unsaid, cancellationToken);

        forTheApplication.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        forThePerson.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static void RequireTheApiAudienceByDefault(IServiceCollection services) =>
        services.AddAuthorizationBuilder().SetDefaultPolicy(ApiAudience());

    private static AuthorizationPolicy ApiAudience() =>
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("aud", "api").Build();

    private static async Task<WebApplication> StartAsync(
        CancellationToken cancellationToken,
        Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication(HeaderAuthentication.Name)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.Name, null);
        builder.Services.AddAuthorization().AddPersonRequirement();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("orders.approve", policy => policy.RequireClaim("department", "finance"));
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        var orders = app.MapGroup("/orders").RequireAuthorization().RequireAPerson();
        orders.MapGet("/mine", (Caller caller) => TypedResults.Ok(caller.Person));
        orders.MapGet("/managed", () => TypedResults.Ok())
            .RequireAuthorization(policy => policy.RequireAssertion(_ => false));
        orders.MapGet("/approved", () => TypedResults.Ok()).RequireAuthorization("orders.approve");
        orders.MapGet("/open", () => TypedResults.Ok()).AllowAnonymous();
        orders.MapGet("/sync", () => TypedResults.Ok()).AllowApplications();
        orders.MapGet("/unsaid", () => TypedResults.Ok())
            .RequireAuthorization(policy => policy.AddRequirements(TokenNamesAPerson.OrAnApplication));
        orders.MapGet("/sync/approved", () => TypedResults.Ok())
            .AllowApplications()
            .RequireAuthorization("orders.approve");
        await app.StartAsync(cancellationToken);
        return app;
    }

    private static HttpClient Client(
        WebApplication app,
        string? claims)
    {
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        if (claims is not null)
        {
            client.DefaultRequestHeaders.Add(HeaderAuthentication.Header, claims);
        }

        return client;
    }

    /// <summary>A project's own policy provider, whose default policy is not the one in the options.</summary>
    private sealed class ApiAudienceByDefault(IOptions<AuthorizationOptions> options) : IAuthorizationPolicyProvider
    {
        private readonly DefaultAuthorizationPolicyProvider configured = new(options);

        public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => Task.FromResult(ApiAudience());

        public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => configured.GetFallbackPolicyAsync();

        public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName) => configured.GetPolicyAsync(policyName);
    }
}
