using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>An argument that may be null, with a constructor default: the model may leave it out.</summary>
public sealed record Search(
    string Text,
    int? Limit = null) : IQuery<Result<int>>;
