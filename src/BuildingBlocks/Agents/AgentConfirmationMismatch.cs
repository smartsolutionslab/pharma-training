using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A run confirms a tool call with another name or other arguments than the call the conversation holds, the one the
/// agent panel showed the user (docs/adr/0059). Neither the model nor any tool saw the run.
/// </summary>
public sealed record AgentConfirmationMismatch()
    : ApiError(
        "agents.confirmation-mismatch",
        "The confirmed call is not the one the assistant asked you to confirm; nothing was sent.",
        HttpStatusCode.Conflict);
