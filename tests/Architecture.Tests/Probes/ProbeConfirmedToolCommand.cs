using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A command made a tool with <c>DispatcherTool.ForConfirmedCommand</c>: it runs only after the user confirmed the call in
/// the agent panel (docs/adr/0059). No endpoint sends it.
/// </summary>
public sealed record ProbeConfirmedToolCommand(string Text) : ICommand<Result<Unit, ApiError>>;
