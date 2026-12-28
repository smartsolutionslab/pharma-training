using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Thumbnails;

/// <summary>
/// Catalog's copy of a course version's thumbnail in its own container (docs/adr/0051, docs/adr/0002): named
/// <c>course-versions/{version}/thumbnail.png|.jpg|.webp</c>, derived from the version and the type and never generated,
/// so a second copy finds the first; read as an attachment with the recorded type's content type, never inline.
/// </summary>
public static class CourseThumbnails
{
    /// <summary>Where Catalog keeps its copy of the version's thumbnail.</summary>
    public static BlobName NameFor(
        CourseVersionIdentifier version,
        ThumbnailType type) =>
        BlobName.From($"course-versions/{version.Value:D}/thumbnail{ExtensionOf(type)}");

    /// <summary>The headers a read URL on the copy is signed with: the type's content type, as an attachment.</summary>
    public static BlobReadHeaders ReadHeadersFor(ThumbnailType type) => BlobReadHeaders.Attachment(ContentTypeOf(type));

    extension(IBlobUrls urls)
    {
        /// <summary>A read URL on Catalog's copy, for the longest a signed URL lives (15 minutes).</summary>
        public async Task<BlobUrl> SignReadUrlAsync(
            CourseVersionIdentifier version,
            ThumbnailType type,
            CancellationToken cancellationToken)
        {
            Ensure.That(urls).IsNotNull();

            return await urls.CreateReadUrlAsync(
                NameFor(version, type),
                BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
                ReadHeadersFor(type),
                cancellationToken);
        }
    }

    /// <summary>
    /// The content type the thumbnail is served with: the recorded type's, never the copied blob's property, since
    /// Editorial accepted the upload only with one of these types.
    /// </summary>
    private static string ContentTypeOf(ThumbnailType type) => type switch
    {
        ThumbnailType.Png => "image/png",
        ThumbnailType.Jpeg => "image/jpeg",
        ThumbnailType.Webp => "image/webp",
        _ => throw new UnreachableException($"Thumbnail type {(int)type} is not defined."),
    };

    private static string ExtensionOf(ThumbnailType type) => type switch
    {
        ThumbnailType.Png => ".png",
        ThumbnailType.Jpeg => ".jpg",
        ThumbnailType.Webp => ".webp",
        _ => throw new UnreachableException($"Thumbnail type {(int)type} is not defined."),
    };
}
