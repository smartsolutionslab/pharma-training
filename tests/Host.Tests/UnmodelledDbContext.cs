using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>Stands in for a module's DbContext: only its schema names the index's table. It is never created.</summary>
public sealed class UnmodelledDbContext(
    DbContextOptions<UnmodelledDbContext> options,
    ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies, Schema)
{
    public const string Schema = "host_tests_unmodelled";
}
