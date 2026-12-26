using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>A module's DbContext as the indexer probes name it in their <c>ModuleVectorIndex</c>; never opened.</summary>
public sealed class ProbeLibraryDbContext(
    DbContextOptions<ProbeLibraryDbContext> options,
    ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies, Schema)
{
    public const string Schema = "probe_library";
}
