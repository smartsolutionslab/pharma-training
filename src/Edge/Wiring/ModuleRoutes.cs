using Yarp.ReverseProxy.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// The edge's route table (ADR-0017): a module's paths, /&lt;module&gt;/..., go to the module's service, which service
/// discovery finds under the module's name. The AppHost names every service it starts under Edge:Modules, by the same
/// convention that names the services, so neither it nor the edge has a line per module. Every body goes to a service
/// behind <c>Expect: 100-continue</c>, so a service's refusal of a body too large reaches the caller (docs/adr/0021).
/// </summary>
public static class ModuleRoutes
{
    private const string Section = "Edge:Modules";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddModuleRoutes(IConfiguration configuration)
        {
            Ensure.That(configuration).IsNotNull();

            var modules = Modules(configuration);
            services.AddReverseProxy()
                .LoadFromMemory(
                    [.. modules.Select(module => new RouteConfig { RouteId = module, ClusterId = module, Match = new RouteMatch { Path = "/" + module + "/{**path}" } })],
                    [.. modules.Select(module => new ClusterConfig
                    {
                        ClusterId = module,
                        Destinations = new Dictionary<string, DestinationConfig>(StringComparer.Ordinal) { [module] = new DestinationConfig { Address = "http://" + module } },
                    })])
                .ForwardBodiesBehindContinue()
                .AddServiceDiscoveryDestinationResolver();

            return services;
        }
    }

    /// <summary>The modules the AppHost started a service for, in the order the services map them in one document.</summary>
    public static IReadOnlyList<string> Modules(IConfiguration configuration)
    {
        Ensure.That(configuration).IsNotNull();

        return [.. configuration.GetSection(Section).GetChildren()
            .Select(module => module.Value)
            .OfType<string>()
            .Order(StringComparer.Ordinal)];
    }
}
