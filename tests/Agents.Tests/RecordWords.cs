using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>
/// A command that acts for the caller: a tool only behind the agent panel's confirmation
/// (<see cref="DispatcherTool"/>'s <c>ForConfirmedCommand</c>, docs/adr/0059).
/// </summary>
public sealed record RecordWords(
    string Text,
    [ActingPerson] Guid RecordedBy) : ICommand<Result<int, ApiError>>;
