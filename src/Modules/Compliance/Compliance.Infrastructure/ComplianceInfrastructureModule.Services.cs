using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class ComplianceInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration)
            // Removes the dead letters and handled envelopes of an erased person's membership messages that arrive after
            // the erasure's purge (#439, docs/adr/0036), under Compliance:ErasedPersonMessageSweep.
            .AddErasedPersonMessageSweep(
                configuration,
                "Compliance",
                ComplianceDbContext.Schema,
                PersonalMessages.Types);
}
