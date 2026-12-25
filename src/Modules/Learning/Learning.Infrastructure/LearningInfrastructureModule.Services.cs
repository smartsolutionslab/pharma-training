using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceContentCompletions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceSessionStarts;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class LearningInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration)
            // Over the event store's staged events, not the DbContext, so no convention finds it.
            .AddScoped<IAnnouncedEvents, AnnouncedEvents>()
            // Announces a stored completion whose announcement never left (#277, docs/adr/0016), and a stored session
            // start (#679), both under Learning:AnnouncementSweep.
            .AddAnnouncementSweep<ReannounceContentCompletions>(configuration, "Learning")
            .AddAnnouncementSweep<ReannounceSessionStarts>(configuration, "Learning")
            // Removes the dead letters and handled envelopes of an erased person's membership messages that arrive after
            // the erasure's purge (#439, docs/adr/0036), under Learning:ErasedPersonMessageSweep.
            .AddErasedPersonMessageSweep(
                configuration,
                "Learning",
                LearningDbContext.Schema,
                PersonalMessages.Types);
}
