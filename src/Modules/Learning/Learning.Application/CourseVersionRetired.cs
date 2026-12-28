using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record CourseVersionRetired(CourseVersionIdentifier Id)
    : ApiError(
        "learning.course-version-retired",
        "The course version is retired; a new learning session cannot start on it. A session already started on it can still be resumed.",
        HttpStatusCode.Conflict);
