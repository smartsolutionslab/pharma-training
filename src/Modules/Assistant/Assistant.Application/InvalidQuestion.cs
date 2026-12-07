using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

public sealed record InvalidQuestion()
    : ApiError(
        "assistant.invalid-question",
        $"A question is 1 to {SearchCourseContent.MaximumQuestionLength} characters and not blank.",
        HttpStatusCode.BadRequest);
