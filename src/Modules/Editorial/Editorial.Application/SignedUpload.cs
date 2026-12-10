using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>A name the module issued for one upload, and the upload URL signed on it.</summary>
public sealed record SignedUpload(
    BlobName Name,
    BlobUrl Url);
