using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;

/// <summary>
/// Signs an upload URL, for fifteen minutes, under a new name for a draft's thumbnail. Nothing is stored: a version
/// submitted in the meantime refuses the thumbnail that names the upload.
/// </summary>
public sealed class RequestThumbnailUploadHandler(
    ICourseVersionStore versions,
    IBlobUrls urls)
    : IQueryHandler<RequestThumbnailUpload, Result<EditorialThumbnailUploadDto>>
{
    public async Task<Result<EditorialThumbnailUploadDto>> HandleAsync(
        RequestThumbnailUpload query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (!Enum.IsDefined(query.Type)) return CourseVersionFailures.InvalidThumbnailType();

        var signed = await IssuedUploads.SignForDraftAsync(
            versions,
            urls,
            query.Version,
            version => ThumbnailUploads.NameFor(version, query.Type),
            cancellationToken);
        return signed switch
        {
            ApiError error => error,
            SignedUpload upload => new ThumbnailUpload(
                upload.Name,
                upload.Url,
                ThumbnailUploads.ContentTypeOf(query.Type),
                UploadSize.From(ThumbnailUploads.MaxBytes)).ToDto(),
        };
    }
}
