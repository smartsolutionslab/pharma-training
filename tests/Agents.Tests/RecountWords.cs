using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A command, which changes state on the model's word: it cannot be a tool until the agent panel confirms it.</summary>
public sealed record RecountWords(string Text) : ICommand<Result<int, ApiError>>;
