using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;

/// <summary>
/// Writes a published version's content document and its test definition document into Editorial's own container, each
/// under its hash, and signs a read URL on each, for the claim checks <c>CourseVersionPublishedV3</c> and
/// <c>TestDefinitionPublishedV2</c> carry (#547, docs/adr/0054). The writes only create: the same version serializes to
/// the same bytes, so a republish or a release finds the blobs already there and writes nothing, while edited content
/// lies under a name of its own. The URLs are signed on every release, for as long as a URL may live, as an attachment
/// of type <c>application/json</c>. Publish, republish and release call it before their first publish, which opens the
/// outbox's transaction, so no storage request runs while rows are held.
/// </summary>
public sealed class PublishedContent(
    IBlobWrites writes,
    IBlobUrls urls)
{
    private const string ContentType = "application/json";

    /// <summary>Releases both documents: the chapters' claim check as <c>Content</c>, the test definition's as <c>Questions</c>.</summary>
    public async Task<(ContentReleaseV1 Content, ContentReleaseV1 Questions)> ReleaseAsync(
        CourseVersion version,
        CancellationToken cancellationToken)
    {
        Ensure.That(writes).IsNotNull();
        Ensure.That(urls).IsNotNull();
        Ensure.That(version).IsNotNull();

        var content = await ReleaseAsync(
            ContentDocuments.Serialize(version.ToCourseVersionContentV1()),
            version,
            "content",
            cancellationToken);
        var questions = await ReleaseAsync(
            ContentDocuments.Serialize(version.ToTestDefinitionContentV1()),
            version,
            "test-definition",
            cancellationToken);
        return (content, questions);
    }

    private async Task<ContentReleaseV1> ReleaseAsync(
        byte[] bytes,
        CourseVersion version,
        string document,
        CancellationToken cancellationToken)
    {
        var sha256 = ContentDocuments.Sha256Of(bytes);
        var name = BlobName.From($"course-versions/{version.Id.Value:D}/published/{document}-{sha256}.json");

        // Created or already there: either way the blob under this name holds exactly these bytes.
        await writes.CreateAsync(name, BinaryData.FromBytes(bytes), ContentType, cancellationToken);
        var readUrl = await urls.CreateReadUrlAsync(
            name,
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment(ContentType),
            cancellationToken);
        return new ContentReleaseV1(sha256, readUrl.Url, readUrl.ExpiresAt);
    }
}
