using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// An assignment the assistant cannot send: a blank or too long course title, no learners, too many, a blank or too
/// long name, or one name twice.
/// </summary>
public sealed record InvalidAssignment() : ApiError(
    "assistant.invalid-assignment",
    "The course title or the learners' names are blank, too long, too many or repeated, or the due date is missing.",
    HttpStatusCode.BadRequest);
