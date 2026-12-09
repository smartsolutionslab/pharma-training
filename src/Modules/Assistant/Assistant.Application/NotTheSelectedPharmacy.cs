using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// In an agent's run, the assistant works only in the pharmacy the run selected, for reading as well as assigning
/// (#662, #684): the call named another pharmacy, or the run selected none.
/// </summary>
public sealed record NotTheSelectedPharmacy() : ApiError(
    "assistant.not-the-selected-pharmacy",
    "The assistant works only in the pharmacy selected in the app; select that pharmacy and ask again.",
    HttpStatusCode.Conflict);
