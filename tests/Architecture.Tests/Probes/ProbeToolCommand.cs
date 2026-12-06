using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A command made a tool: the model would change state without the user confirming it.</summary>
public sealed record ProbeToolCommand(string Text) : ICommand<Result<Unit, ApiError>>;
