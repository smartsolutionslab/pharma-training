using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A question that is blank or longer than its use case takes: the search's tool takes up to
/// <see cref="SearchQuestion.MaximumLength"/> characters, a question to the assistant up to
/// <see cref="AssistantQuestion.MaximumLength"/>, so the message names no limit.
/// </summary>
public sealed record InvalidQuestion()
    : ApiError(
        "assistant.invalid-question",
        "The question is blank or too long.",
        HttpStatusCode.BadRequest);
