using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;

public sealed class AssistantModule : IModule
{
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddModuleInfrastructure<AssistantModule>(configuration);
        services.AddEdgeModules();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup("/assistant").MapModuleEndpoints<AssistantModule>();
}
