using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A list of collections of absent values, the inner one by inheritance: no tool can describe it.</summary>
public sealed record Ledger(List<AmountCollection> Batches) : IQuery<Result<int, ApiError>>;
