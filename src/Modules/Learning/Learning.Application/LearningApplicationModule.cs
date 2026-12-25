using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>
/// The module's Application layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in LearningApplicationModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class LearningApplicationModule
{
    private static readonly Type Layer = typeof(LearningApplicationModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddLearningApplication()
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
