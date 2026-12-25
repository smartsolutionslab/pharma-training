using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestChapterUpload;

/// <summary>
/// Signs an upload URL, for fifteen minutes, under a new name for a draft's PDF or video. Nothing is stored: a version
/// published in the meantime refuses the chapter that names the upload.
/// </summary>
public sealed class RequestChapterUploadHandler(
    ICourseVersionStore versions,
    IBlobUrls urls)
    : IQueryHandler<RequestChapterUpload, Result<EditorialChapterUploadDto>>
{
    public async Task<Result<EditorialChapterUploadDto>> HandleAsync(
        RequestChapterUpload query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Kind is not (EditorialChapterKind.Pdf or EditorialChapterKind.Video))
        {
            return CourseVersionFailures.InvalidUploadKind();
        }

        var kind = query.Kind.ToDomain();
        var signed = await IssuedUploads.SignForDraftAsync(
            versions,
            urls,
            query.Version,
            version => ChapterUploads.NameFor(version, kind),
            cancellationToken);
        return signed switch
        {
            ApiError error => error,
            SignedUpload upload => new ChapterUpload(
                upload.Name,
                upload.Url,
                ChapterUploads.ContentTypeOf(kind),
                ChapterUploads.MaxBytesOf(kind)).ToDto(),
        };
    }
}
