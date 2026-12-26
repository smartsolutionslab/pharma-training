using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The edge's own token (audience <c>pharma-training-agents</c>) reaches the list of a service's agents and nothing else,
/// and a user's token (audience <c>pharma-training-api</c>) reaches both (#628).
/// </summary>
public sealed class ApiAudiencesTests
{
    [Fact]
    public void A_host_accepts_tokens_of_both_audiences()
    {
        using var services = Services();

        var options = services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

        options.TokenValidationParameters.ValidAudiences.ShouldNotBeNull().ShouldBe(
            [ApiAudiences.Api, ApiAudiences.Agents],
            ignoreOrder: true);
    }

    [Fact]
    public async Task The_default_policy_refuses_the_edges_token()
    {
        using var services = Services();

        var result = await AuthorizeAsync(services, Principal(ApiAudiences.Agents), DefaultPolicy);

        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task The_policy_of_the_list_of_agents_admits_the_edges_token()
    {
        using var services = Services();

        var result = await AuthorizeAsync(services, Principal(ApiAudiences.Agents), ListAgentsPolicy);

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_users_token_passes_the_default_policy_and_the_policy_of_the_list_of_agents()
    {
        using var services = Services();
        var user = Principal(ApiAudiences.Api, "account");

        (await AuthorizeAsync(services, user, DefaultPolicy)).Succeeded.ShouldBeTrue();
        (await AuthorizeAsync(services, user, ListAgentsPolicy)).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_token_of_another_audience_passes_neither_policy()
    {
        using var services = Services();
        var stranger = Principal("account");

        (await AuthorizeAsync(services, stranger, DefaultPolicy)).Succeeded.ShouldBeFalse();
        (await AuthorizeAsync(services, stranger, ListAgentsPolicy)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task No_one_signed_in_passes_the_policy_of_the_list_of_agents()
    {
        using var services = Services();

        var claimsPrincipal = new ClaimsPrincipal(new ClaimsIdentity());
        var result = await AuthorizeAsync(services, claimsPrincipal, ListAgentsPolicy);

        result.Succeeded.ShouldBeFalse();
    }

    private static async Task<AuthorizationPolicy> DefaultPolicy(IAuthorizationPolicyProvider policies) => await policies.GetDefaultPolicyAsync();

    private static async Task<AuthorizationPolicy> ListAgentsPolicy(IAuthorizationPolicyProvider policies) =>
        (await policies.GetPolicyAsync(ApiAudiences.ListAgentsPolicy)).ShouldNotBeNull();

    private static async Task<AuthorizationResult> AuthorizeAsync(
        ServiceProvider services,
        ClaimsPrincipal principal,
        Func<IAuthorizationPolicyProvider, Task<AuthorizationPolicy>> policy) =>
        await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            principal,
            null,
            await policy(services.GetRequiredService<IAuthorizationPolicyProvider>()));

    /// <summary>A bearer token's principal, as the JWT handler builds it, with an <c>aud</c> claim per audience.</summary>
    private static ClaimsPrincipal Principal(params string[] audiences)
    {
        IEnumerable<Claim> claims =
        [
            new Claim("sub", Guid.CreateVersion7().ToString()),
            .. audiences.Select(audience => new Claim("aud", audience)),
        ];

        return new(new ClaimsIdentity(claims, JwtBearerDefaults.AuthenticationScheme));
    }

    private static ServiceProvider Services()
    {
        IEnumerable<KeyValuePair<string, string?>> initialData =
        [
            new("Authentication:Authority", "http://localhost/realms/unused"),
        ];

        return new ServiceCollection()
            .AddLogging()
            .AddKeycloakAuthentication(
                new ConfigurationBuilder().AddInMemoryCollection(initialData).Build(),
                new HostingEnvironment { EnvironmentName = "Development" })
            .BuildServiceProvider();
    }
}
