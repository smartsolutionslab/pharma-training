using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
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

        // What the request knows about the panel's run, shared by its handler and the tools it sends (#662).
        services.AddScoped<AssistantRun>();

        // The per-user limit on the questions to the assistant, read once here (docs/adr/0020, #616 D13).
        services.AddUserRateLimit(AssistantLimits.From(configuration));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup("/assistant").MapModuleEndpoints<AssistantModule>();
}
