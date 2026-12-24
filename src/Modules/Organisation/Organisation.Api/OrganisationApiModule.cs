using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api;

/// <summary>
/// The module's Api layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in OrganisationApiModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class OrganisationApiModule
{
    private static readonly Type Layer = typeof(OrganisationApiModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddOrganisationApi()
        {
            services
                .AddModulePolicies(Layer);
            AddOwnServices(services);
            return services;
        }
    }

    static partial void AddOwnServices(IServiceCollection services);
}
