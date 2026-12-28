using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// An endpoint is anonymous only where it is mapped, with <c>.AllowAnonymous()</c>; everything else requires
/// authorization. Module routes inherit it from their group, so this catches what is mapped beside a group or on the
/// host. It reads the host's own endpoint table once in Development and once in Production, so an endpoint mapped in
/// only one of them is checked too.
/// </summary>
public sealed class EveryEndpointDeclaresItsAuthorization : IArchitectureRule
{
    public string Description => "Every endpoint of the host requires authorization or is mapped with AllowAnonymous().";

    public RuleScope Scope(ArchitectureModel model) =>
        ServiceHostEntryPoints.Scope.And(MappedHosts.EndpointsOf(model, ServiceHostEntryPoints.All));

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. Undeclared(Environments.Development)
            .Concat(Undeclared(Environments.Production))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    private static List<string> Undeclared(string environment) =>
        [.. ServiceHostEntryPoints.All.SelectMany(entryPoint => Undeclared(entryPoint, environment))];

    private static List<string> Undeclared(
        Type entryPoint,
        string environment)
    {
        var services = MappedHosts.Of(entryPoint, environment);
        return [.. services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count == 0)
            .Select(endpoint => $"{Name(endpoint)} is mapped with neither RequireAuthorization() nor AllowAnonymous().")];
    }

    private static string Name(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        var route = "/" + endpoint.RoutePattern.RawText?.TrimStart('/');
        return methods.Count == 0 ? route : $"{string.Join(',', methods)} {route}";
    }
}
