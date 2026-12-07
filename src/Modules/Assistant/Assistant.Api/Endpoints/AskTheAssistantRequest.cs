namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>A question to the assistant, and the pharmacy the user selected in the app, if any (#616 D13).</summary>
public sealed record AskTheAssistantRequest(
    string? Question,
    Guid? PharmacyId);
