using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The model's answer to a question was empty (#616 D13): the model failed, not the caller.</summary>
public sealed record NoAnswer()
    : ApiError(
        "assistant.no-answer",
        "The assistant gave no answer; try again.",
        HttpStatusCode.BadGateway);
