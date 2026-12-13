using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceSessionStarts;

/// <summary>One pass of Learning's announcement sweep of session starts (#679): announce every stored start whose announcement never left.</summary>
public sealed record ReannounceSessionStarts : ICommand<Result<Unit, ApiError>>;
