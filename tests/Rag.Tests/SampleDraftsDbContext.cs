using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>Stands in for a module's DbContext: only its schema is used, to keep the replace-and-remove test apart. It is never created.</summary>
public sealed class SampleDraftsDbContext(
    DbContextOptions<SampleDraftsDbContext> options,
    IServiceProvider services)
    : ModuleDbContext(options, services, Schema)
{
    public const string Schema = "rag_tests_drafts";
}
