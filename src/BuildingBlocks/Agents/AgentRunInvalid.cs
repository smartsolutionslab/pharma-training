using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A run's body is not a conversation the host can take: not an AG-UI run, or one AG-UI's types read but cannot turn
/// into chat messages, such as a message of a role with no chat role, media that does not decode or a tool call whose
/// arguments are not JSON (#750). One message whatever the library refused, so no exception text reaches the caller.
/// Nothing was sent to the model.
/// </summary>
public sealed record AgentRunInvalid()
    : ApiError(
        "agents.invalid-input",
        "The request is not a conversation the assistant can take.",
        HttpStatusCode.BadRequest);
