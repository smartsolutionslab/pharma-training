namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The body that asks for a thumbnail upload URL: the image's type, Png, Jpeg or Webp.</summary>
public sealed record EditorialThumbnailUploadRequest(EditorialThumbnailType Type);
