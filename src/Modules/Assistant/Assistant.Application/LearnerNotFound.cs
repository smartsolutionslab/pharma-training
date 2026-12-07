using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A learner's name, compared in full after trimming, collapsing whitespace, NFC and case, matches no active member of
/// the pharmacy.
/// </summary>
public sealed record LearnerNotFound() : ApiError(
    "assistant.learner-not-found",
    "A learner's name matches no active member of the pharmacy.",
    HttpStatusCode.NotFound);
