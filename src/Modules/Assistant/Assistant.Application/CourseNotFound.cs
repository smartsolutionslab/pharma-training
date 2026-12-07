using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A course title, compared in full after trimming, collapsing whitespace, NFC and case, matches no course of the
/// catalog.
/// </summary>
public sealed record CourseNotFound() : ApiError(
    "assistant.course-not-found",
    "No course of the catalog has this title.",
    HttpStatusCode.NotFound);
