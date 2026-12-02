using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;

/// <summary>Makes an uploaded image a draft's thumbnail (#503), naming the blob a thumbnail upload for the version answered.</summary>
public sealed record SetThumbnail(
    CourseVersionId Version,
    BlobReference File) : ICommand<Result<Unit, ApiError>>;
