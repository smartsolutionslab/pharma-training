using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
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
    IClaimCheckReads claimChecks,
    ILogger<CourseVersionPublishedV3Consumer> logger)
{
    private const string NoNul = "must not contain a NUL character.";

    private readonly ICourseVersionStore versions = versions;
    private readonly ICatalogUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;
    private readonly ILogger<CourseVersionPublishedV3Consumer> logger = logger;

    // Reading the claim check may copy the released document in one request and read the copy in another, each up to
    // the copy's network timeout (10 minutes), so the message gets 30 minutes instead of Wolverine's 60 seconds (#547).
    [ConsumerTimeout(30)]

    public async Task HandleAsync(
        CourseVersionPublishedV3 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, rather than by the database: a poison message then dead-letters with a message that says why.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();
        Ensure.That(message.Title).IsNotNull();
        EnsureNoNul(message.Title, nameof(message.Title));
        if (message.Description is not null)
        {
            Ensure.That(message.Description)
                .IsNotNullOrWhiteSpace()
                .HasMaxLength(CourseVersion.DescriptionMaxLength);
            EnsureNoNul(message.Description, nameof(message.Description));
        }

        Ensure.That(message.Content).IsNotNull();
        Ensure.That(message.Content.ReadUrl).IsNotNull();
        Ensure.That(message.Content.Sha256).IsNotNull().Matches(Sha256(), "must be 64 lower-case hex characters.");

        var id = message.ToCourseVersionIdentifier();
        if (await versions.ExistsAsync(id, cancellationToken)) return;

        var read = await claimChecks.ReadAsync(
            new BlobUrl(message.Content.ReadUrl, message.Content.ExpiresAt),
            message.Content.Sha256,
            message.ToContentCopyName(),
            cancellationToken);
        switch (read)
        {
            case ClaimCheckContent content:
                await StoreAsync(
                    message,
                    id,
                    ContentDocuments.Deserialize<CourseVersionContentV1>(content.Bytes.Span),
                    cancellationToken);
                break;
            case ClaimCheckExpired:
                await unitOfWork.PublishAsync(message.ToCatalogCourseVersionContentRequestedV1());
                await unitOfWork.CommitAsync(cancellationToken);
                break;
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256();

    private static void EnsureNoNul(
        string? value,
        string name)
    {
        // An absent value holds no NUL; whether it may be absent is checked where it is required.
        if (value is null) return;

        Ensure.That(value, name).Satisfies(
            text => !text.Contains('\0', StringComparison.Ordinal),
            NoNul);
    }

    private static void EnsureChapters(
        CourseVersionPublishedV3 message,
        CourseVersionContentV1 document)
    {
        Ensure.That(document.CourseVersionId.ToString(), nameof(document.CourseVersionId))
            .Satisfies(
                _ => document.CourseVersionId == message.CourseVersionId,
                $"must be the published version's, {message.CourseVersionId:D}.");
        Ensure.That(document.Chapters).IsNotNull();
        HashSet<Guid> chapterIds = [];
        foreach (var chapter in document.Chapters)
        {
            Ensure.That(chapter, "Chapters[]").IsNotNull();
            var at = $"Chapters[{chapter.Position}]";
            Ensure.That(chapter.ChapterId, $"{at}.ChapterId").IsNotEmpty();
            Ensure.That(
                chapter.ChapterId.ToString(),
                $"{at}.ChapterId").Satisfies(
                _ => chapterIds.Add(chapter.ChapterId),
                "A chapter id may appear once in a version.");
            Ensure.That(chapter.Title, $"{at}.Title").IsNotNull();
            EnsureNoNul(chapter.Title, $"{at}.Title");
            EnsureNoNul(chapter.Text, $"{at}.Text");
            EnsureNoNul(chapter.File, $"{at}.File");
        }
    }

    private async Task StoreAsync(
        CourseVersionPublishedV3 message,
        CourseVersionIdentifier id,
        CourseVersionContentV1 document,
        CancellationToken cancellationToken)
    {
        EnsureChapters(message, document);
        List<CourseChapter> chapters = [.. document.Chapters.Select(chapter => chapter.ToCourseChapter(id))];
        var courseVersion = CourseVersion.Published(
            id,
            message.ToCourseIdentifier(),
            message.ToVersionNumber(),
            message.ToCourseTitle(),
            message.ToValidityMonths(),
            message.ToCourseDescription(),
            chapters);
        versions.Add(courseVersion);
        await unitOfWork.CommitAsync(cancellationToken);
        LogListed(logger, message.CourseId, message.CourseVersionId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {CourseVersion} of course {Course} is in the catalogue.")]
    private static partial void LogListed(
        ILogger logger,
        Guid course,
        Guid courseVersion);
}
