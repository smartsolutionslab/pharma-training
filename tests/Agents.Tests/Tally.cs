using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A request with absent values inside a list: no tool can describe it, so it cannot become one.</summary>
public sealed record Tally(IReadOnlyList<Option<int>> Counts) : IQuery<Result<int, ApiError>>;
