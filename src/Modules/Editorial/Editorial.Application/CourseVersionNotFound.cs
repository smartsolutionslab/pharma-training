using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record CourseVersionNotFound(CourseVersionIdentifier Id)
    : ApiError("editorial.course-version-not-found", "There is no such course version.", HttpStatusCode.NotFound);
