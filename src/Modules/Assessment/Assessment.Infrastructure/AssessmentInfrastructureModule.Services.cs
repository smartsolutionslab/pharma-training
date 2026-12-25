using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.ReannounceExhaustions;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.ReannounceTestFailures;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.ReannounceTestPasses;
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
            .AddScoped<IAnnouncedEvents, AnnouncedEvents>()
            // Announces a stored test pass, failure or lock whose announcement never left (#277, #307, docs/adr/0016),
            // each sweep on its own interval, all under Assessment:AnnouncementSweep.
            .AddAnnouncementSweep<ReannounceTestPasses>(configuration, "Assessment")
            .AddAnnouncementSweep<ReannounceTestFailures>(configuration, "Assessment")
            .AddAnnouncementSweep<ReannounceExhaustions>(configuration, "Assessment");
}
