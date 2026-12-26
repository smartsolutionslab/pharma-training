using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Api;

/// <summary>
/// The module's Api layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in CatalogApiModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class CatalogApiModule
{
    private static readonly Type Layer = typeof(CatalogApiModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCatalogApi()
        {
            services
                .AddModulePolicies(Layer);
            AddOwnServices(services);
            return services;
        }
    }

    static partial void AddOwnServices(IServiceCollection services);
}
