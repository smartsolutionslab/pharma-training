using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>Stands in for a module's DbContext: only its schema is used, to keep the replace-and-remove test apart. It is never created.</summary>
public sealed class SampleDraftsDbContext(
    DbContextOptions<SampleDraftsDbContext> options,
    ModuleDbContextDependencies dependencies)
    : ModuleDbContext(
        options,
        dependencies,
        Schema)
{
    public const string Schema = "rag_tests_drafts";
}
