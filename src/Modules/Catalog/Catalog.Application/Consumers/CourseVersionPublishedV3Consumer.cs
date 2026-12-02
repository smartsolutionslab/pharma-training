using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published, once, with the course's description and the chapters of its
/// <see cref="CourseVersionContentV1"/> document, read through its claim check into Catalog's own copy,
/// <c>course-versions/{version}/content-{sha256}.json</c> (#547, docs/adr/0054). A published version never changes, so a
/// version already stored means its event was handled, whatever the event's identifier: a second delivery, a republish
/// or a release with a new URL changes nothing and reads nothing (docs/adr/0019). A claim check that expired before
/// Catalog copied the document asks Editorial for a new release with <see cref="CatalogCourseVersionContentRequestedV1"/>
/// and stores nothing.
/// </summary>
public sealed partial class CourseVersionPublishedV3Consumer(
    ICourseVersionStore versions,
    ICatalogUnitOfWork unitOfWork,
    IClaimCheckReads claimChecks)
{
    private const string NoNul = "must not contain a NUL character.";

    private readonly ICourseVersionStore versions = versions;
    private readonly ICatalogUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    // Reading the claim check may copy the released document in one request and read the copy in another, each up to
    // the copy's network timeout (10 minutes), so the message gets 30 minutes instead of Wolverine's 60 seconds (#547).
    [ConsumerTimeout(30)]

    public async Task HandleAsync(
        CourseVersionPublishedV3 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, rather than by the database: a poison message then dead-letters with a message that says why.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId, nameof(message.CourseId)).IsNotEmpty();
        Ensure.That(message.CourseVersionId, nameof(message.CourseVersionId)).IsNotEmpty();
        Ensure.That(message.Title, nameof(message.Title)).IsNotNull();
        EnsureNoNul(message.Title, nameof(message.Title));
        if (message.Description is not null)
        {
            Ensure.That(message.Description, nameof(message.Description))
                .IsNotNullOrWhiteSpace()
                .HasMaxLength(CourseVersion.DescriptionMaxLength);
            EnsureNoNul(message.Description, nameof(message.Description));
        }

        Ensure.That(message.Content, nameof(message.Content)).IsNotNull();
        Ensure.That(message.Content.ReadUrl, nameof(message.Content.ReadUrl)).IsNotNull();
        Ensure.That(
            message.Content.Sha256,
            nameof(message.Content.Sha256)).IsNotNull().Matches(Sha256(), "must be 64 lower-case hex characters.");

        if (await versions.ExistsAsync(message.CourseVersionId, cancellationToken)) return;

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
                await unitOfWork.PublishAsync(new CatalogCourseVersionContentRequestedV1(message.CourseVersionId));
                await unitOfWork.CommitAsync(cancellationToken);
                break;
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256();

    private static void EnsureNoNul(
        string? value,
        string name) =>
        Ensure.That(value ?? string.Empty, name).Satisfies(
            text => !text.Contains('\0', StringComparison.Ordinal),
            NoNul);

    private static void EnsureChapters(
        CourseVersionPublishedV3 message,
        CourseVersionContentV1 document)
    {
        Ensure.That(document.CourseVersionId.ToString(), nameof(document.CourseVersionId))
            .Satisfies(
                _ => document.CourseVersionId == message.CourseVersionId,
                $"must be the published version's, {message.CourseVersionId:D}.");
        Ensure.That(document.Chapters, nameof(document.Chapters)).IsNotNull();
        HashSet<Guid> chapterIds = [];
        foreach (var chapter in document.Chapters)
        {
            Ensure.That(chapter, "Chapters[]").IsNotNull();
            var at = $"Chapters[{chapter.Position}]";
            Ensure.That(chapter.ChapterId, $"{at}.ChapterId").IsNotEmpty();
            Ensure.That(chapter.ChapterId.ToString(), $"{at}.ChapterId").Satisfies(
                _ => chapterIds.Add(chapter.ChapterId),
                "A chapter id may appear once in a version.");
            Ensure.That(chapter.Title, $"{at}.Title").IsNotNull();
            EnsureNoNul(chapter.Title, $"{at}.Title");
            EnsureNoNul(chapter.Text, $"{at}.Text");
            EnsureNoNul(chapter.File, $"{at}.File");
        }
    }

    private static CourseChapter ToChapter(
        Guid courseVersionId,
        CourseChapterV1 chapter) => new()
        {
            CourseVersionId = courseVersionId,
            ChapterId = chapter.ChapterId,
            Position = chapter.Position,
            Title = chapter.Title,
            Kind = ToKind(chapter.Kind),
            VideoDurationSeconds = chapter.VideoDurationSeconds,
            Text = chapter.Text,
            File = chapter.File,
        };

    private static ChapterKind ToKind(ChapterKindV1 kind) => kind switch
    {
        ChapterKindV1.Text => ChapterKind.Text,
        ChapterKindV1.Pdf => ChapterKind.Pdf,
        ChapterKindV1.Video => ChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in the catalog."),
    };

    private async Task StoreAsync(
        CourseVersionPublishedV3 message,
        CourseVersionContentV1 document,
        CancellationToken cancellationToken)
    {
        EnsureChapters(message, document);
        versions.Add(new CourseVersion
        {
            Id = message.CourseVersionId,
            CourseId = message.CourseId,
            VersionNumber = message.VersionNumber,
            Title = message.Title,
            ValidityMonths = message.ValidityMonths,
            Description = message.Description,
            Chapters = [.. document.Chapters.Select(chapter => ToChapter(message.CourseVersionId, chapter))],
        });
        await unitOfWork.CommitAsync(cancellationToken);
    }
}
