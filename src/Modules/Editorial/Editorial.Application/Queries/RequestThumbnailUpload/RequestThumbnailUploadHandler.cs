using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;

/// <summary>
/// Signs an upload URL, for fifteen minutes, under a new name for a draft's thumbnail. Nothing is stored: a version
/// submitted in the meantime refuses the thumbnail that names the upload.
/// </summary>
public sealed class RequestThumbnailUploadHandler(ICourseVersionStore versions, IBlobUrls urls)
    : IQueryHandler<RequestThumbnailUpload, Result<EditorialThumbnailUploadDto, ApiError>>
{
    public async Task<Result<EditorialThumbnailUploadDto, ApiError>> HandleAsync(RequestThumbnailUpload query, CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (!Enum.IsDefined(query.Type))
        {
            return Failure(CourseVersionFailures.InvalidThumbnailType());
        }

        if (query.Version == Guid.Empty)
        {
            return Failure(CourseVersionFailures.NotFound(query.Version));
        }

        var version = CourseVersionId.From(query.Version);
        var found = await versions.FindAsync(version, cancellationToken);
        if (!found.HasValue)
        {
            return Failure(CourseVersionFailures.NotFound(query.Version));
        }

        var accepts = found.Value.AcceptsUploads();
        if (accepts.IsFailure)
        {
            return Failure(CourseVersionFailures.From(accepts.Error));
        }

        var name = ThumbnailUploads.NameFor(version, query.Type);
        var url = await urls.CreateUploadUrlAsync(name, BlobUrlLifetime.From(BlobUrlLifetime.Maximum), cancellationToken);
        return Success(new ThumbnailUpload(name, url, ThumbnailUploads.ContentTypeOf(query.Type), ThumbnailUploads.MaxBytes).ToDto());
    }
}
