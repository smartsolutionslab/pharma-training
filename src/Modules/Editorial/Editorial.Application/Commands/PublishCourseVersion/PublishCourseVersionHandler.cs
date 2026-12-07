using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;

/// <summary>
/// Publishes the version and supersedes the course's published versions in one save (ADR 0007), so a course never
/// keeps two: a predecessor changed by another save since it was loaded makes the commit lose its race, and nothing
/// is saved. Only a publish that succeeds supersedes anything. In the same save it announces the version and its test
/// through the unit of work, so a refused or lost publish sends nothing (ADR 0002): it writes the version's chapters as a
/// content document under its hash and the test's questions (with the solutions, for Assessment only) as a test
/// definition document, and announces them as <c>CourseVersionPublishedV3</c> and <c>TestDefinitionPublishedV2</c>, each
/// with a claim check on its document (#547, docs/adr/0054). Since #553 it no longer sends
/// <c>CourseVersionPublishedV1</c>, <c>CourseVersionPublishedV2</c> or <c>TestDefinitionPublishedV1</c>, whose size grew
/// with the course. When the version has PDF or video chapters, it also signs a fifteen-minute inline read URL on each
/// file and releases them in the same save (<c>ChapterFilesReleasedV1</c>), for Learning to copy into its own container
/// (#41, ADR 0002); a refused publish signs nothing. It releases its thumbnail, when it has one, last, with a
/// fifteen-minute attachment read URL (<c>CourseThumbnailReleasedV1</c>, #503, docs/adr/0051). It signs and writes the
/// documents before the first publish, which opens the outbox's transaction, so none of that runs while the version's
/// rows are held; a publish that loses its race may leave the documents written, and sends nothing. Last, it requests the
/// course's content index (<c>CourseContentIndexRequestedV1</c>, #616) in the same save, so the published content is
/// indexed again.
/// </summary>
public sealed class PublishCourseVersionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IBlobUrls urls,
    IBlobWrites writes,
    ReviewSettings review,
    TimeProvider time,
    ILogger<PublishCourseVersionHandler>? logger = null)
    : ICommandHandler<PublishCourseVersion, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        PublishCourseVersion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await versions.FindForUpdateAsync(command.Version, cancellationToken);
        if (!found.HasValue) return Failure(CourseVersionFailures.NotFound(command.Version.Value));

        var version = found.Value;
        var predecessors = await versions.ListPublishedForUpdateAsync(version.Course, cancellationToken);

        var published = version.Publish(command.Editor, review.Policy, Timestamp.From(time.GetUtcNow()));
        if (published.IsFailure) return Failure(CourseVersionFailures.From(published.Error));

        foreach (var predecessor in predecessors.Where(predecessor => predecessor.Id != version.Id))
        {
            predecessor.Supersede();
        }

        // Before the first publish, which opens the outbox's transaction: signing may ask the storage service for a key.
        var readUrls = await urls.SignReadUrlsAsync(version, cancellationToken);
        var thumbnailUrl = await urls.SignThumbnailReadUrlAsync(
            version,
            logger ?? NullLogger<PublishCourseVersionHandler>.Instance,
            cancellationToken);
        var (content, questions) = await new PublishedContent(writes, urls).ReleaseAsync(version, cancellationToken);
        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV3(content));
        await unitOfWork.PublishAsync(version.ToTestDefinitionPublishedV2(questions));
        if (readUrls.Count > 0)
        {
            foreach (var release in version.ToChapterFileReleasesV1(readUrls))
            {
                await unitOfWork.PublishAsync(release);
            }
        }

        if (thumbnailUrl.HasValue)
        {
            await unitOfWork.PublishAsync(version.ToCourseThumbnailReleasedV1(thumbnailUrl.Value));
        }

        await unitOfWork.PublishAsync(new CourseContentIndexRequestedV1(version.Course.Value));

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure) return Failure(CourseVersionFailures.LostRace(saved.Error, command.Version.Value));

        return Success(Unit.Value);
    }
}
