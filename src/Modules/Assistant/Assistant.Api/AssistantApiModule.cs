using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;

/// <summary>
/// The module's Api layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in AssistantApiModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class AssistantApiModule
{
    private static readonly Type Layer = typeof(AssistantApiModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddAssistantApi()
        {
            services
                .AddModulePolicies(Layer);
            AddOwnServices(services);
            return services;
        }
    }

    static partial void AddOwnServices(IServiceCollection services);
}
