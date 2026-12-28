using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

namespace Microsoft.Extensions.DependencyInjection;

public static class EdgeModulesRegistration
{
    /// <summary>The edge, as service discovery names it.</summary>
    private static readonly Uri Address = new("http://host");

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the other modules the assistant's tools reach through the edge as the caller (#616 D10, D20):
        /// <see cref="EdgeModules"/>, a typed client of the host's <c>IHttpClientFactory</c> at <c>http://host</c>, so it
        /// has the host's service discovery and resilience pipeline (it retries the GETs; the one POST gets one
        /// attempt), with <see cref="CallerTokenHandler"/> copying the caller's bearer token. The primary handler stays
        /// the host's.
        /// </summary>
        public IServiceCollection AddEdgeModules()
        {
            Ensure.That(services).IsNotNull();

            services.AddHttpContextAccessor();
            services.AddTransient<CallerTokenHandler>();
            services.AddHttpClient<ICourseContent, EdgeModules>(
                    EdgeModules.Client,
                    client => client.BaseAddress = Address)
                .AddHttpMessageHandler<CallerTokenHandler>();
            services.AddHttpClient<IMyAssignments, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<ITeamCompliance, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<ICourseCatalog, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<IPharmacyMembers, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<ICourseAssignments, EdgeModules>(EdgeModules.Client);
            return services;
        }
    }
}
