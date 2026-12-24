using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure;

/// <summary>
/// The module's Infrastructure layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in LearningInfrastructureModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class LearningInfrastructureModule
{
    private static readonly Type Layer = typeof(LearningInfrastructureModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddLearningInfrastructure(IConfiguration configuration)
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
