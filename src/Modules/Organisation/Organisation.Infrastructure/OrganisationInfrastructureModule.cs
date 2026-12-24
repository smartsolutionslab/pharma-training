using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// The module's Infrastructure layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in OrganisationInfrastructureModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class OrganisationInfrastructureModule
{
    private static readonly Type Layer = typeof(OrganisationInfrastructureModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddOrganisationInfrastructure(IConfiguration configuration)
        {
            services
                .AddModuleDbContextOf(Layer, configuration)
                .AddModuleUnitOfWork(Layer)
                .AddModuleEventStore(Layer, configuration)
                .AddModuleAdapters(Layer);
            AddOwnServices(services, configuration);
            return services;
        }
    }

    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration);
}
