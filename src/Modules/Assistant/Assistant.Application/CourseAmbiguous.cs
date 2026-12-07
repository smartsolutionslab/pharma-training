using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A course title, compared in full, matches more than one course of the catalog, so it names no course for sure.
/// </summary>
public sealed record CourseAmbiguous() : ApiError(
    "assistant.course-ambiguous",
    "More than one course of the catalog has this title.",
    HttpStatusCode.Conflict);
