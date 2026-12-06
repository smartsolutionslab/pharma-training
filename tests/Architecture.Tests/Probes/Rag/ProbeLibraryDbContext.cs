using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>A module's DbContext as the indexer probes name it in their <c>ModuleVectorIndex</c>; never opened.</summary>
public sealed class ProbeLibraryDbContext(
    DbContextOptions<ProbeLibraryDbContext> options,
    IServiceProvider services)
    : ModuleDbContext(options, services, Schema)
{
    public const string Schema = "probe_library";
}
