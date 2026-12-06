using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query whose acting person sits inside a value it holds, not among its own members: it cannot be a tool.</summary>
public sealed record WordsOfAReading(
    string Text,
    Reading Reading) : IQuery<Result<string, ApiError>>;
