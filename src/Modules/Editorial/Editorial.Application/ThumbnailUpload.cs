using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>An upload issued for a thumbnail (#503): the name the module chose, its signed URL, and what the blob must be.</summary>
public sealed record ThumbnailUpload(
    BlobName Name,
    BlobUrl Url,
    UploadContentType ContentType,
    UploadSize MaxBytes);
