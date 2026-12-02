using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published, once, with the chapter structure of its
/// <see cref="CourseVersionContentV1"/> document, read through its claim check into Learning's own copy,
/// <c>course-versions/{version}/content-{sha256}.json</c> (#547, docs/adr/0054): the structure a session takes at start.
/// A version is published once, so a version already stored means its event was handled, whatever the event's identifier
/// or payload: a second delivery, a republish or a release with a new URL changes nothing and reads nothing, and the first
/// one wins. The primary key backs the check: of two deliveries racing, the loser's insert fails and its retry finds the
/// row. A claim check that expired before Learning copied the document asks Editorial for a new release with
/// <see cref="LearningCourseVersionContentRequestedV1"/> and stores nothing. A video chapter must carry its duration, which
/// progress reports are judged against (ADR 0024); a copy without one is refused, since the first delivery's copy stays
/// for good.
/// </summary>
public sealed partial class CourseVersionPublishedV3Consumer(
    ICourseVersionCopies versions,
    ILearningUnitOfWork unitOfWork,
    IClaimCheckReads claimChecks)
{
    private readonly ICourseVersionCopies versions = versions;
    private readonly ILearningUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    // Reading the claim check may copy the released document in one request and read the copy in another, each up to
    // the copy's network timeout (10 minutes), so the message gets 30 minutes instead of Wolverine's 60 seconds (#547).
    [ConsumerTimeout(30)]

    public async Task HandleAsync(
        CourseVersionPublishedV3 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId, nameof(message.CourseId)).IsNotEmpty();
        Ensure.That(message.CourseVersionId, nameof(message.CourseVersionId)).IsNotEmpty();
        Ensure.That(message.Content, nameof(message.Content)).IsNotNull();
        Ensure.That(message.Content.ReadUrl, nameof(message.Content.ReadUrl)).IsNotNull();
        Ensure.That(
            message.Content.Sha256,
            nameof(message.Content.Sha256)).IsNotNull().Matches(Sha256(), "must be 64 lower-case hex characters.");

        if (await versions.ExistsAsync(CourseVersionId.From(message.CourseVersionId), cancellationToken)) return;

        var read = await claimChecks.ReadAsync(
            new BlobUrl(message.Content.ReadUrl, message.Content.ExpiresAt),
            message.Content.Sha256,
            BlobName.From($"course-versions/{message.CourseVersionId:D}/content-{message.Content.Sha256}.json"),
            cancellationToken);
        switch (read)
        {
            case ClaimCheckContent content:
                await StoreAsync(
                    message,
                    ContentDocuments.Deserialize<CourseVersionContentV1>(content.Bytes.Span),
                    cancellationToken);
                break;
            case ClaimCheckExpired:
                await unitOfWork.PublishAsync(new LearningCourseVersionContentRequestedV1(message.CourseVersionId));
                await unitOfWork.CommitAsync(cancellationToken);
                break;
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256();

    private static void EnsureChapters(
        CourseVersionPublishedV3 message,
        CourseVersionContentV1 document)
    {
        Ensure.That(document.CourseVersionId.ToString(), nameof(document.CourseVersionId))
            .Satisfies(
                _ => document.CourseVersionId == message.CourseVersionId,
                $"must be the published version's, {message.CourseVersionId:D}.");
        Ensure.That(document.Chapters, nameof(document.Chapters)).IsNotNull();
        Ensure.That(document.Chapters.Count, nameof(document.Chapters)).AtLeast(1);
        HashSet<Guid> chapterIds = [];
        foreach (var chapter in document.Chapters)
        {
            Ensure.That(chapter, nameof(document.Chapters)).IsNotNull();
            Ensure.That(chapter.ChapterId, nameof(chapter.ChapterId)).IsNotEmpty();
            Ensure.That(chapter.ChapterId.ToString(), nameof(chapter.ChapterId)).Satisfies(
                _ => chapterIds.Add(chapter.ChapterId),
                "A chapter id may appear once in a version.");
            Ensure.That(chapter.Position, nameof(chapter.Position)).AtLeast(1);
            if (chapter.Kind == ChapterKindV1.Video)
            {
                Ensure.That(chapter.VideoDurationSeconds.GetValueOrDefault(), nameof(chapter.VideoDurationSeconds))
                    .Satisfies(
                        _ => chapter.VideoDurationSeconds is >= 1 and <= VideoDuration.MaxSeconds,
                        "A video chapter lasts 1 to 14,400 seconds.");
            }
        }
    }

    private static ChapterKind KindOf(ChapterKindV1 kind) => kind switch
    {
        ChapterKindV1.Text => ChapterKind.Text,
        ChapterKindV1.Pdf => ChapterKind.Pdf,
        ChapterKindV1.Video => ChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in Learning."),
    };

    private async Task StoreAsync(
        CourseVersionPublishedV3 message,
        CourseVersionContentV1 document,
        CancellationToken cancellationToken)
    {
        EnsureChapters(message, document);
        versions.Add(new CourseVersionCopy
        {
            Id = message.CourseVersionId,
            CourseId = message.CourseId,
            VersionNumber = message.VersionNumber,
            Chapters = [.. document.Chapters.Select(chapter => new CourseVersionChapterCopy
            {
                CourseVersionId = message.CourseVersionId,
                ChapterId = chapter.ChapterId,
                Position = chapter.Position,
                Kind = KindOf(chapter.Kind),
                VideoDurationSeconds = chapter.VideoDurationSeconds,
            })],
        });
        await unitOfWork.CommitAsync(cancellationToken);
    }
}
