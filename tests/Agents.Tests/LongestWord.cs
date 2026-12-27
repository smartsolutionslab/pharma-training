using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query with an argument the model may give as null: the sample agent's tool <c>longest_word</c>.</summary>
public sealed record LongestWord(
    string Text,
    int? AtLeast) : IQuery<Result<string>>;
