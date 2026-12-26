using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>
/// The module's Application layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in CertificationApplicationModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class CertificationApplicationModule
{
    private static readonly Type Layer = typeof(CertificationApplicationModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCertificationApplication()
        {
            services
                .AddModuleHandlers(Layer)
                .AddModuleDomainEventReactions(Layer)
                .AddModuleAgentConversations(Layer);
            AddOwnServices(services);
            return services;
        }
    }

    static partial void AddOwnServices(IServiceCollection services);
}
