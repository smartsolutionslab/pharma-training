using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;

/// <summary>
/// Publishes the version and supersedes the course's published versions in one save (ADR 0007), so a course never
/// keeps two: a predecessor changed by another save since it was loaded makes the commit lose its race, and nothing
/// is saved. Only a publish that succeeds supersedes anything. In the same save it announces the version
/// (<c>CourseVersionPublishedV1</c>, without questions) and its test (<c>TestDefinitionPublishedV1</c>, with the
/// solutions, for Assessment only) through the unit of work, so a refused or lost publish sends nothing (ADR 0002).
/// When the version has PDF or video chapters, it also signs a fifteen-minute inline read URL on each file and releases
/// them in the same save (<c>ChapterFilesReleasedV1</c>), for Learning to copy into its own container (#41, ADR 0002); a
/// refused publish signs nothing. It signs before the first publish, which opens the outbox's transaction, so no
/// signing runs while the version's rows are held. Since #503 it also announces the version as
/// <c>CourseVersionPublishedV2</c>, with its description, right after V1, and releases its thumbnail, when it has one,
/// last, with a fifteen-minute attachment read URL (<c>CourseThumbnailReleasedV1</c>, docs/adr/0051). Since #547 it
/// writes the version's chapters as a content document under its hash, before the first publish as well, and announces
/// the version as <c>CourseVersionPublishedV3</c>, with a claim check on that document, right after V2 (docs/adr/0054);
/// likewise it writes the test's questions as a test definition document and announces the test as
/// <c>TestDefinitionPublishedV2</c>, with a claim check on it, right after test definition V1; a publish that loses its
/// race may leave the documents written, and sends nothing.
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
    public async Task<Result<Unit, ApiError>> HandleAsync(PublishCourseVersion command, CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await versions.FindForUpdateAsync(command.Version, cancellationToken);
        if (!found.HasValue)
        {
            return Failure(CourseVersionFailures.NotFound(command.Version.Value));
        }

        var version = found.Value;
        var predecessors = await versions.ListPublishedForUpdateAsync(version.Course, cancellationToken);

        var published = version.Publish(command.Editor, review.Policy, Timestamp.From(time.GetUtcNow()));
        if (published.IsFailure)
        {
            return Failure(CourseVersionFailures.From(published.Error));
        }

        foreach (var predecessor in predecessors.Where(predecessor => predecessor.Id != version.Id))
        {
            predecessor.Supersede();
        }

        // Before the first publish, which opens the outbox's transaction: signing may ask the storage service for a key.
        var readUrls = await urls.SignReadUrlsAsync(version, cancellationToken);
        var thumbnailUrl = await urls.SignThumbnailReadUrlAsync(version, logger ?? NullLogger<PublishCourseVersionHandler>.Instance, cancellationToken);
        var (content, questions) = await new PublishedContent(writes, urls).ReleaseAsync(version, cancellationToken);
        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV1());
        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV2());
        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV3(content));
        await unitOfWork.PublishAsync(version.ToTestDefinitionPublishedV1());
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

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return Failure(CourseVersionFailures.LostRace(saved.Error, command.Version.Value));
        }

        return Success(Unit.Value);
    }
}
