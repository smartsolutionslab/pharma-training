using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record CourseVersionNotFound(CourseVersionIdentifier Id)
    : ApiError(
        "learning.course-version-not-found",
        "Learning holds no such course version; a version just published may not have reached it yet.",
        HttpStatusCode.NotFound);
