using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// The edge's own token carries the audience of the agents alone and opens the list of a service's agents, nothing else
/// (#628). A host accepts that token as signed in, so every other endpoint must ask for the API's audience, which the
/// default policy does. ASP.NET Core leaves the default policy out as soon as an endpoint carries a policy object of its
/// own, so each endpoint is asked with such a token as the authorization middleware asks it.
/// </summary>
public sealed class OnlyTheAgentListAdmitsTheEdgesToken : IArchitectureRule
{
    private const string AgentList = "host.list-agents";

    private static readonly Claim[] EdgeClaims =
    [
        new Claim("aud", "pharma-training-agents"),
        new Claim("sub", Guid.CreateVersion7().ToString()),
    ];

    private static readonly ClaimsPrincipal Edge = new(new ClaimsIdentity(EdgeClaims, "edge"));

    public string Description => "Only the list of a service's agents admits the edge's own token.";

    public RuleScope Scope(ArchitectureModel model) =>
        ServiceHostEntryPoints.Scope.And(MappedHosts.EndpointsOf(model, ServiceHostEntryPoints.All));

    /// <summary>A policy object of the endpoint's own, beside which ASP.NET Core leaves out the default policy.</summary>
    public RuleProbe Probe => RuleProbe.Mapping(endpoints => endpoints
        .MapGet("/planted", () => "planted")
        .RequireAuthorization(policy => policy.RequireAuthenticatedUser()));

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. model.HostsOf(ServiceHostEntryPoints.All, Environments.Production)
            .SelectMany(Admitting)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(route => $"{route} admits a token of the agents' audience alone: it must require the default policy.")];
    }

    private static List<string> Admitting(IServiceProvider services) =>
        [.. services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
                && !endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(data => data.Policy == AgentList))
            .Where(endpoint => AdmitsAsync(services, endpoint).GetAwaiter().GetResult())
            .Select(endpoint => "/" + endpoint.RoutePattern.RawText?.TrimStart('/'))];

    private static async Task<bool> AdmitsAsync(
        IServiceProvider services,
        RouteEndpoint endpoint)
    {
        var policy = await AuthorizationPolicy.CombineAsync(
            services.GetRequiredService<IAuthorizationPolicyProvider>(),
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
        if (policy is null) return true;

        await using var scope = services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        return (await authorization.AuthorizeAsync(Edge, null, policy)).Succeeded;
    }
}
