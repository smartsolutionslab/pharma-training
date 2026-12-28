using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;

/// <summary>
/// What announces a published version, signed before it is published: the publish, the republish (ADR 0019) and the
/// release of its content (#547, docs/adr/0054) sign everything first, since the first publish opens the outbox's
/// transaction and no storage request may run while rows are held, then publish it through the unit of work, in one
/// order: <c>CourseVersionPublishedV3</c>, <c>TestDefinitionPublishedV2</c>, each <c>ChapterFilesReleasedV1</c> and the
/// <c>CourseThumbnailReleasedV1</c>. What each caller sends besides, and how it commits, stays with the caller.
/// </summary>
public sealed class CourseVersionAnnouncement
{
    private readonly CourseVersion version;
    private readonly ContentReleaseV1 content;
    private readonly ContentReleaseV1 questions;
    private readonly Dictionary<ChapterIdentifier, BlobUrl> readUrls;
    private readonly BlobUrl? thumbnailUrl;

    private CourseVersionAnnouncement(
        CourseVersion version,
        ContentReleaseV1 content,
        ContentReleaseV1 questions,
        Dictionary<ChapterIdentifier, BlobUrl> readUrls,
        BlobUrl? thumbnailUrl)
    {
        this.version = version;
        this.content = content;
        this.questions = questions;
        this.readUrls = readUrls;
        this.thumbnailUrl = thumbnailUrl;
    }

    /// <summary>Whether the announcement releases the version's PDF and video files: it signed a read URL on one.</summary>
    public bool ReleasesFiles => readUrls.Count > 0;

    /// <summary>Whether the announcement releases the version's thumbnail: it signed a read URL on it.</summary>
    public bool ReleasesThumbnail => thumbnailUrl is not null;

    /// <summary>
    /// The whole announcement of a publish or a republish, signed in this order: a read URL on each PDF and video
    /// chapter's file (#41), one on the thumbnail (#503, docs/adr/0051), whose unknown name is logged on
    /// <paramref name="logger"/>, then both documents written and signed (<see cref="PublishedContent"/>).
    /// </summary>
    public static async Task<CourseVersionAnnouncement> SignAsync(
        CourseVersion version,
        IBlobWrites writes,
        IBlobUrls urls,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Ensure.That(urls).IsNotNull();

        var readUrls = await urls.SignReadUrlsAsync(version, cancellationToken);
        var thumbnailUrl = await urls.SignThumbnailReadUrlAsync(
            version.Id,
            version.Thumbnail,
            logger,
            cancellationToken);
        var (content, questions) = await new PublishedContent(writes, urls).ReleaseAsync(version, cancellationToken);
        return new CourseVersionAnnouncement(version, content, questions, readUrls, thumbnailUrl);
    }

    /// <summary>
    /// The release of a published version's content alone (#547): both documents written and signed, and nothing else,
    /// neither its files nor its thumbnail.
    /// </summary>
    public static async Task<CourseVersionAnnouncement> SignContentAsync(
        CourseVersion version,
        IBlobWrites writes,
        IBlobUrls urls,
        CancellationToken cancellationToken)
    {
        var (content, questions) = await new PublishedContent(writes, urls).ReleaseAsync(version, cancellationToken);
        return new CourseVersionAnnouncement(version, content, questions, [], thumbnailUrl: null);
    }

    /// <summary>
    /// Publishes the announcement through the unit of work, mapped now: the version, its test definition, each file's
    /// release, when it signed any, and the thumbnail's release, when it signed one.
    /// </summary>
    public async Task PublishAsync(IEditorialUnitOfWork unitOfWork)
    {
        Ensure.That(unitOfWork).IsNotNull();

        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV3(content));
        await unitOfWork.PublishAsync(version.ToTestDefinitionPublishedV2(questions));
        if (readUrls.Count > 0)
        {
            foreach (var release in version.ToChapterFileReleasesV1(readUrls))
            {
                await unitOfWork.PublishAsync(release);
            }
        }

        if (thumbnailUrl is not null)
        {
            await unitOfWork.PublishAsync(version.ToCourseThumbnailReleasedV1(thumbnailUrl));
        }
    }
}
