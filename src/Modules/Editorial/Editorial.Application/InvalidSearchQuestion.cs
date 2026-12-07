using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record InvalidSearchQuestion()
    : ApiError(
        "editorial.invalid-search-question",
        $"A search's question is 1 to {SearchCourseContent.MaximumQuestionLength} characters and not blank.",
        HttpStatusCode.BadRequest);
