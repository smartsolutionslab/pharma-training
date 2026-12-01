namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The body that sets a draft's description; nullable so that a body without it is refused with the module's code.</summary>
public sealed record EditorialDescriptionRequest(string? Description);
