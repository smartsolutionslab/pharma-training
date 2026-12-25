using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>A module's DbContext beside its event store: it has nothing to save, or its save ends with <paramref name="failure"/>.</summary>
public sealed class TestDbContext(Exception? failure = null) : DbContext
{
    /// <summary>A provider, as a module's context has one; nothing here opens a connection.</summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql();

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<TestRow>();

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        failure is null ? Task.FromResult(0) : Task.FromException<int>(failure);
}
