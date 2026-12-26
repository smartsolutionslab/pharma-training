using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>Stands in for a module's DbContext: only its schema is used, to keep the replacing tests apart. It is never created.</summary>
public sealed class SampleCoursesDbContext(
    DbContextOptions<SampleCoursesDbContext> options,
    ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies, Schema)
{
    public const string Schema = "rag_tests_courses";
}
