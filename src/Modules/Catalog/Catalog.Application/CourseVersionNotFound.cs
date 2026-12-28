using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;

public sealed record CourseVersionNotFound(CourseVersionIdentifier Id)
    : ApiError("catalog.course-version-not-found", "There is no such course version.", HttpStatusCode.NotFound);
