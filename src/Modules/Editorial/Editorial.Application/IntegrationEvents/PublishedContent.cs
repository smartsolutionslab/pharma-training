using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;

/// <summary>
/// Writes a published version's content document into Editorial's own container under its hash, and signs a read URL on
/// it, for the claim check <c>CourseVersionPublishedV3</c> carries (#547, docs/adr/0054). The write only creates: the
/// same version serializes to the same bytes, so a republish or a release finds the blob already there and writes
/// nothing, while edited content lies under a name of its own. The URL is signed on every release, for as long as a URL
/// may live, as an attachment of type <c>application/json</c>. Publish, republish and release call it before their first
/// publish, which opens the outbox's transaction, so no storage request runs while rows are held.
/// </summary>
public sealed class PublishedContent(IBlobWrites writes, IBlobUrls urls)
{
    private const string ContentType = "application/json";

    public async Task<ContentReleaseV1> ReleaseAsync(CourseVersion version, CancellationToken cancellationToken)
    {
        Ensure.That(writes).IsNotNull();
        Ensure.That(urls).IsNotNull();
        Ensure.That(version).IsNotNull();

        var bytes = ContentDocuments.Serialize(version.ToCourseVersionContentV1());
        var sha256 = ContentDocuments.Sha256Of(bytes);
        var name = BlobName.From($"course-versions/{version.Id.Value:D}/published/content-{sha256}.json");

        // Created or already there: either way the blob under this name holds exactly these bytes.
        await writes.CreateAsync(name, BinaryData.FromBytes(bytes), ContentType, cancellationToken);
        var readUrl = await urls.CreateReadUrlAsync(name, BlobUrlLifetime.From(BlobUrlLifetime.Maximum), BlobReadHeaders.Attachment(ContentType), cancellationToken);
        return new ContentReleaseV1(sha256, readUrl.Url, readUrl.ExpiresAt);
    }
}
