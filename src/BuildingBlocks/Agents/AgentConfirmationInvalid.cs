using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A run's <c>resume</c> does not answer the tool calls the conversation's last assistant turn left open, each exactly
/// once, as a tool approval or a cancellation (docs/adr/0059). Neither the model nor any tool saw the run.
/// </summary>
public sealed record AgentConfirmationInvalid()
    : ApiError(
        "agents.invalid-confirmation",
        "The answer to the assistant's request for confirmation does not fit the conversation; nothing was sent.",
        HttpStatusCode.BadRequest);
