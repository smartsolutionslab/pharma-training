namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>A row of a module's own table, which its DbContext saves.</summary>
public sealed class TestRow
{
    public required Guid Id { get; init; }
}
