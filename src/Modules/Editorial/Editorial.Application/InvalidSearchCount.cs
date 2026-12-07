using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record InvalidSearchCount()
    : ApiError(
        "editorial.invalid-search-count",
        $"A search asks for 1 to {SearchCourseContent.MaximumCount} passages.",
        HttpStatusCode.BadRequest);
