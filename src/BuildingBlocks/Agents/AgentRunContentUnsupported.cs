using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A run's conversation holds something an agent does not take: anything but text, tool calls, their results and
/// approvals of a call, such as an image, a link or a file, whatever its size (docs/adr/0059, #683). Nothing was sent
/// to the model.
/// </summary>
public sealed record AgentRunContentUnsupported()
    : ApiError(
        "agents.unsupported-content",
        "The assistant takes text only; the conversation holds something else, such as an image or a file.",
        HttpStatusCode.BadRequest);
