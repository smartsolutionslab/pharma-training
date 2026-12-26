using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;

/// <summary>
/// The module's Api layer in the container: the conventions that read its assembly, then the module's own
/// services, which <c>AddOwnServices</c> registers in AssessmentApiModule.Services.cs, a file the
/// project owns. Without that file the compiler drops the call (ADR-0023).
/// </summary>
public static partial class AssessmentApiModule
{
    private static readonly Type Layer = typeof(AssessmentApiModule);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddAssessmentApi()
        {
            services
                .AddModulePolicies(Layer);
            AddOwnServices(services);
            return services;
        }
    }

    static partial void AddOwnServices(IServiceCollection services);
}
