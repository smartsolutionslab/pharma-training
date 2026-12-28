using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;

/// <summary>A short-lived URL that uploads one thumbnail of the type for a draft, under a name the module chooses (#503).</summary>
public sealed record RequestThumbnailUpload(
    CourseVersionIdentifier Version,
    ThumbnailType Type) : IQuery<Result<EditorialThumbnailUploadDto>>;
