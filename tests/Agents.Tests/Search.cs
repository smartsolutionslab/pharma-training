using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>An Option argument with a constructor default: a tool still requires it, and null means None.</summary>
public sealed record Search(
    string Text,
    Option<int> Limit = default) : IQuery<Result<int, ApiError>>;
