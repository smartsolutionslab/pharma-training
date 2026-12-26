using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;

public sealed class EditorialModule : IModule
{
    /// <summary>The module's layers in the container, each its conventions and then its own services (ADR-0023).</summary>
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddEditorialApplication()
            .AddEditorialInfrastructure(configuration)
            .AddEditorialApi();

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup("/editorial").MapModuleEndpoints<EditorialModule>();
}
