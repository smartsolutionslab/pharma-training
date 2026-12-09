using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A run's conversation is longer than an agent takes: more messages, or more characters in them, than the host's bound
/// (docs/adr/0059), or a body larger than the endpoint reads (#683). Nothing was sent to the model.
/// </summary>
public sealed record AgentRunTooLarge()
    : ApiError(
        "agents.run-too-large",
        "The conversation is too long for the assistant; start a new one.",
        HttpStatusCode.RequestEntityTooLarge);
