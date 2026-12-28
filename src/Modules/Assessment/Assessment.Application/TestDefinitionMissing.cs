using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>The test definition of the examination's course version has not arrived from Editorial yet (ADR 0012).</summary>
public sealed record TestDefinitionMissing(CourseVersionIdentifier CourseVersionId)
    : ApiError(
        "assessment.test-definition-missing",
        "The test of this course version has not arrived yet; try again later.",
        HttpStatusCode.Conflict);
