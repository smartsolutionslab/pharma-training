using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A user reached their limit of questions to the assistant (#616 D13, docs/adr/0020).</summary>
public sealed record AnswerLimitReached()
    : ApiError(
        "assistant.answer-limit-reached",
        "You have reached your limit of questions to the assistant; try again later.",
        HttpStatusCode.TooManyRequests);
