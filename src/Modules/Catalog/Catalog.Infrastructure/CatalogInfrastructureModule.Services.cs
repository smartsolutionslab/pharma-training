using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class CatalogInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration);
}
