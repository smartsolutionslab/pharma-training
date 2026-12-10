using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// No service lists an agent of the name a run asked for: the service's <c>POST /&lt;module&gt;/agents/{name}</c> and
/// the edge's <c>POST /agents/{name}</c> answer it alike (#750). The caller knows the name it sent, so the message does
/// not repeat it (ADR 0027).
/// </summary>
public sealed record AgentNotFound()
    : ApiError(
        "agents.not-found",
        "There is no agent of that name.",
        HttpStatusCode.NotFound);
