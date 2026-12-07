using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A question that is blank or longer than its use case takes: the search's tool takes up to
/// <see cref="Queries.SearchCourseContent.SearchCourseContent.MaximumQuestionLength"/> characters, a question to the
/// assistant up to <see cref="Queries.AskTheAssistant.AskTheAssistant.MaximumQuestionLength"/>, so the message names no
/// limit.
/// </summary>
public sealed record InvalidQuestion()
    : ApiError(
        "assistant.invalid-question",
        "The question is blank or too long.",
        HttpStatusCode.BadRequest);
