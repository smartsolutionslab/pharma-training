using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// In a run of the panel's agent, a course is assigned only in the pharmacy the panel selected, and the call named
/// another, or the panel selected none (#662).
/// </summary>
public sealed record NotTheSelectedPharmacy() : ApiError(
    "assistant.not-the-selected-pharmacy",
    "The assistant assigns courses only in the pharmacy selected in the panel; select that pharmacy and ask again.",
    HttpStatusCode.Conflict);
