using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>A command an agent's tool sends only after the user confirmed the call in the agent panel (docs/adr/0059).</summary>
public sealed record RecordWords(
    string Text,
    int Times) : ICommand<Result<int, ApiError>>;
