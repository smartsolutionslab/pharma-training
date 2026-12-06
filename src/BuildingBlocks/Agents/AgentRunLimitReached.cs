using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>A signed-in user reached their limit of agent runs, a minute's or a day's (docs/adr/0059).</summary>
public sealed record AgentRunLimitReached()
    : ApiError(
        "agents.limit-reached",
        "You have reached your limit of requests to the assistant; try again later.",
        HttpStatusCode.TooManyRequests);
