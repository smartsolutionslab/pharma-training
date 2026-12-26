using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>Stands in for a module's DbContext: only its schema is used, to keep the test of a search the index answers short apart. It is never created.</summary>
public sealed class SampleLibraryDbContext(
    DbContextOptions<SampleLibraryDbContext> options,
    ModuleDbContextDependencies dependencies)
    : ModuleDbContext(
        options,
        dependencies,
        Schema)
{
    public const string Schema = "rag_tests_library";
}
