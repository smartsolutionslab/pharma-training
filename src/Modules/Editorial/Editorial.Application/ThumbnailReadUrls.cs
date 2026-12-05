using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// Signs a read URL on a version's thumbnail (#503, docs/adr/0051): for the editor's preview, and for the release a
/// publish or republish sends (ADR 0019). A URL is a bearer credential that lives fifteen minutes, so each is signed when
/// it is used, and none is stored.
/// </summary>
public static partial class ThumbnailReadUrls
{
    extension(IBlobUrls urls)
    {
        /// <summary>
        /// A read URL on the version's thumbnail, for as long as a URL may live, as an attachment of its type; none without a
        /// thumbnail. A thumbnail whose name has no thumbnail's extension, which only a row changed past the module's rules
        /// holds, is signed and released nowhere and logged as a warning, rather than failing the read or the publish.
        /// </summary>
        public async Task<Option<BlobUrl>> SignThumbnailReadUrlAsync(
            CourseVersion version,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            Ensure.That(urls).IsNotNull();
            Ensure.That(version).IsNotNull();
            Ensure.That(logger).IsNotNull();

            if (version.Thumbnail is not { } thumbnail) return Option<BlobUrl>.None;

            var type = ThumbnailUploads.TypeOf(thumbnail);
            if (!type.HasValue)
            {
                UnknownThumbnail(logger, version.Id.Value, thumbnail.Value);
                return Option<BlobUrl>.None;
            }

            // A thumbnail is a name the module issued, so it is a blob name.
            var url = await urls.CreateReadUrlAsync(
                BlobName.From(thumbnail.Value),
                BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
                ThumbnailUploads.ReadHeadersFor(type.Value),
                cancellationToken);
            return Option<BlobUrl>.Some(url);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The course version {Version} holds the thumbnail {Thumbnail}, which is no name a thumbnail upload issues; it is neither signed nor released.")]
    private static partial void UnknownThumbnail(
        ILogger logger,
        Guid version,
        string thumbnail);
}
