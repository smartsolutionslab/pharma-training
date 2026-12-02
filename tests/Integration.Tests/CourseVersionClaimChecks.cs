using System.Text.Json;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Editorial's <c>CourseVersionPublishedV3</c> as a test sends it (#547, docs/adr/0054), the way Editorial's
/// <c>PublishedContent</c> releases it: the version's chapters written once as a <see cref="CourseVersionContentV1"/>
/// document into Editorial's own container, under its hash, and a fifteen-minute read URL signed on it. V3 reaches
/// Catalog, Learning, Certification and Compliance at once, and Catalog and Learning read the document through the URL,
/// so every hand-built V3 carries a release they can follow, also one sent for Certification's or Compliance's sake.
/// </summary>
internal static class CourseVersionClaimChecks
{
    public const string PublishedType = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV3";

    private const string ContentType = "application/json";

    /// <summary>
    /// The version as V3 announces it: its fields and a claim check on its chapters, released now. The chapters are any
    /// record with <see cref="CourseChapterV1"/>'s properties, the kind by its name, as the tests' V1 and V2 shapes are.
    /// </summary>
    public static async Task<Announcement> AnnouncedAsync<TChapter>(
        AspireFixture aspire,
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        int validityMonths,
        string? description,
        IReadOnlyList<TChapter> chapters,
        Guid eventIdentifier,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var content = await ReleaseAsync(
            aspire,
            courseVersionId,
            chapters,
            TimeProvider.System.GetUtcNow(),
            cancellationToken);
        return new Announcement(
            courseId,
            courseVersionId,
            versionNumber,
            title,
            validityMonths,
            description,
            content,
            new AnnouncementMetadata(eventIdentifier, occurredAt));
    }

    /// <summary>
    /// Writes the chapters' document into Editorial's container, as Editorial does (created, or already there with the
    /// same bytes), and answers the claim check on it with a read URL signed at <paramref name="signedAt"/>: one signed
    /// more than fifteen minutes ago has expired.
    /// </summary>
    public static async Task<ContentReleaseV1> ReleaseAsync<TChapter>(
        AspireFixture aspire,
        Guid courseVersionId,
        IReadOnlyList<TChapter> chapters,
        DateTimeOffset signedAt,
        CancellationToken cancellationToken)
    {
        var bytes = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, ChaptersOf(chapters)));
        var sha256 = ContentDocuments.Sha256Of(bytes);
        var name = BlobName.From($"course-versions/{courseVersionId:D}/published/content-{sha256}.json");
        await new AzureBlobWrites(await EditorialBlobsAsync(aspire, cancellationToken)).CreateAsync(
            name,
            BinaryData.FromBytes(bytes),
            ContentType,
            cancellationToken);
        var readUrl = await SignAsync(aspire, name.Value, signedAt, cancellationToken);
        return new ContentReleaseV1(sha256, readUrl.Url, readUrl.ExpiresAt);
    }

    /// <summary>
    /// A read URL on a blob of Editorial's container, signed at <paramref name="signedAt"/> as Editorial signs a claim
    /// check's: for fifteen minutes, as an attachment of type <c>application/json</c>.
    /// </summary>
    public static async Task<BlobUrl> SignAsync(
        AspireFixture aspire,
        string name,
        DateTimeOffset signedAt,
        CancellationToken cancellationToken) =>
        await new AzureBlobUrls(await EditorialBlobsAsync(aspire, cancellationToken), new FakeTimeProvider(signedAt))
            .CreateReadUrlAsync(
                BlobName.From(name),
                BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
                BlobReadHeaders.Attachment(ContentType),
                cancellationToken);

    private static List<CourseChapterV1> ChaptersOf<TChapter>(IReadOnlyList<TChapter> chapters) =>
        JsonSerializer.Deserialize<List<CourseChapterV1>>(
            JsonSerializer.SerializeToUtf8Bytes(chapters, JsonSerializerOptions.Web),
            JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("The chapters serialized to no list.");

    private static async Task<IConfiguration> EditorialBlobsAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        await aspire.App.ResourceNotifications.WaitForResourceHealthyAsync("editorial-blobs", cancellationToken);
        var connectionString = await aspire.App.GetConnectionStringAsync("editorial-blobs", cancellationToken)
            ?? throw new InvalidOperationException("editorial-blobs has no connection string.");
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:blobs"] = connectionString })
            .Build();
    }

    /// <summary><c>CourseVersionPublishedV3</c> as Editorial's Wolverine sends it, camelCase on the wire.</summary>
    public sealed record Announcement(
        Guid CourseId,
        Guid CourseVersionId,
        int VersionNumber,
        string Title,
        int ValidityMonths,
        string? Description,
        ContentReleaseV1 Content,
        AnnouncementMetadata Metadata);

    public sealed record AnnouncementMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);
}
