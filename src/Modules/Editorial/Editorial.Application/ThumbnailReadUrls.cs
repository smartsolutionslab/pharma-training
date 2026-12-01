using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// Signs a read URL on a version's thumbnail (#503, docs/adr/0051): for the editor's preview, and for the release a
/// publish or republish sends (ADR 0019). A URL is a bearer credential that lives fifteen minutes, so each is signed when
/// it is used, and none is stored.
/// </summary>
public static class ThumbnailReadUrls
{
    /// <summary>A read URL on the version's thumbnail, for as long as a URL may live, as an attachment of its type; none without a thumbnail.</summary>
    public static async Task<Option<BlobUrl>> SignThumbnailReadUrlAsync(this IBlobUrls urls, CourseVersion version, CancellationToken cancellationToken)
    {
        Ensure.That(urls).IsNotNull();
        Ensure.That(version).IsNotNull();

        if (version.Thumbnail is not { } thumbnail)
        {
            return Option<BlobUrl>.None;
        }

        // A thumbnail is a name the module issued, so it is a blob name.
        var url = await urls.CreateReadUrlAsync(
            BlobName.From(thumbnail.Value),
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            ThumbnailUploads.ReadHeadersFor(ThumbnailUploads.TypeOf(thumbnail)),
            cancellationToken);
        return Option<BlobUrl>.Some(url);
    }
}
