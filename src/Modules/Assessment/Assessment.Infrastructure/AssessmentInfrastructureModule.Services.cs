using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class AssessmentInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration)
            // Over the event store's staged events, not the DbContext, so no convention finds it.
            .AddScoped<IAnnouncedEvents, AnnouncedEvents>();
}
