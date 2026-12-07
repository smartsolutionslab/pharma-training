using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

namespace Microsoft.Extensions.DependencyInjection;

public static class EdgeModulesRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the other modules the assistant's tools read through the edge as the caller (#616 D10):
        /// <see cref="EdgeModules"/>, a typed client of the host's <c>IHttpClientFactory</c> at <c>http://host</c>, so it
        /// has the host's service discovery and resilience pipeline (its calls are GETs, which it retries), with
        /// <see cref="CallerTokenHandler"/> copying the caller's bearer token. The primary handler stays the host's.
        /// </summary>
        public IServiceCollection AddEdgeModules()
        {
            Ensure.That(services).IsNotNull();

            services.AddHttpContextAccessor();
            services.AddTransient<CallerTokenHandler>();
            services.AddHttpClient<ICourseContent, EdgeModules>(
                    EdgeModules.Client,
                    client => client.BaseAddress = EdgeModules.Address)
                .AddHttpMessageHandler<CallerTokenHandler>();
            services.AddHttpClient<IMyAssignments, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<ITeamCompliance, EdgeModules>(EdgeModules.Client);
            services.AddHttpClient<ICourseCatalog, EdgeModules>(EdgeModules.Client);
            return services;
        }
    }
}
