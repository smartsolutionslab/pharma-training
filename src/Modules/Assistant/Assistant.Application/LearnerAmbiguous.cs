using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A learner's name, compared in full, matches more than one active member of the pharmacy, so it names nobody for
/// sure.
/// </summary>
public sealed record LearnerAmbiguous() : ApiError(
    "assistant.learner-ambiguous",
    "A learner's name matches more than one active member of the pharmacy.",
    HttpStatusCode.Conflict);
