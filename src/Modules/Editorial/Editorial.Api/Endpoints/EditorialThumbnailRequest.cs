namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The body that sets a draft's thumbnail: the blob name a thumbnail upload for the version answered, never a URL.</summary>
public sealed record EditorialThumbnailRequest(string? File);
