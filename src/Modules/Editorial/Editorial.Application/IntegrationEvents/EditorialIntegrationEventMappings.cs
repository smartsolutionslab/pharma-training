using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;

/// <summary>
/// How a course version is announced to other modules; pure, no I/O. The course version goes out with its chapters
/// and without questions; its test, with the solutions, goes out separately and to Assessment only; the files of its PDF
/// and video chapters go out with the read URLs Editorial signed on them, for Learning to copy (#41); its retirement
/// names the course and the version. Since #503 the version also goes out as V2, V1 with its description, and its
/// thumbnail on its own with the read URL Editorial signed on it (docs/adr/0051). Since #547 the chapters also go out
/// as a content document, and V3 carries V2's fields with a claim check on that document instead of the chapters;
/// likewise the questions go out as a test definition document, and test definition V2 carries V1's fields with a claim
/// check on it (docs/adr/0054).
/// </summary>
public static class EditorialIntegrationEventMappings
{
    /// <summary>
    /// How often a learner may attempt a test: "höchstens 3 Versuche", "später evtl. konfigurierbar"
    /// (<c>docs/domain/README.md</c>). Fixed for MVP 1, so a constant rather than configuration.
    /// </summary>
    public const int MaxAttempts = 3;

    /// <summary>
    /// The most files one <see cref="ChapterFilesReleasedV1"/> carries (#554, docs/adr/0054): a version's files go out
    /// across as many releases as they need, so no release grows with the version. Twenty files with 2 KB read URLs stay
    /// below 64 KiB, a quarter of Service Bus Standard's 256 KB (docs/adr/0053).
    /// </summary>
    public const int FilesPerRelease = 20;

    public static CourseVersionPublishedV1 ToCourseVersionPublishedV1(this CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        return new CourseVersionPublishedV1(
            version.Course.Value,
            version.Id.Value,
            version.Number.Value,
            version.Title.Value,
            version.Blueprint.Validity.Value,
            [.. version.Chapters.Select((chapter, index) => new CourseChapterV1(
                chapter.Id.Value,
                index + 1,
                chapter.Title.Value,
                chapter.Kind.ToV1(),
                chapter.Duration?.Value,
                chapter.Text?.Value,
                chapter.File?.Value))]);
    }

    /// <summary>V1's payload with the course's description after it (#503); none for a version published before descriptions.</summary>
    public static CourseVersionPublishedV2 ToCourseVersionPublishedV2(this CourseVersion version)
    {
        var first = version.ToCourseVersionPublishedV1();
        return new CourseVersionPublishedV2(
            first.CourseId,
            first.CourseVersionId,
            first.VersionNumber,
            first.Title,
            first.ValidityMonths,
            first.Chapters,
            version.Description?.Value);
    }

    /// <summary>The version's chapters as the content document the claim check points at (#547, docs/adr/0054): V2's chapters, in order, with their text.</summary>
    public static CourseVersionContentV1 ToCourseVersionContentV1(this CourseVersion version)
    {
        var first = version.ToCourseVersionPublishedV1();
        return new CourseVersionContentV1(first.CourseVersionId, first.Chapters);
    }

    /// <summary>V2's fields without the chapters, and the claim check on the content document (#547, docs/adr/0054).</summary>
    public static CourseVersionPublishedV3 ToCourseVersionPublishedV3(this CourseVersion version, ContentReleaseV1 content)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(content).IsNotNull();

        return new CourseVersionPublishedV3(
            version.Course.Value,
            version.Id.Value,
            version.Number.Value,
            version.Title.Value,
            version.Blueprint.Validity.Value,
            version.Description?.Value,
            content);
    }

    public static TestDefinitionPublishedV1 ToTestDefinitionPublishedV1(this CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        return new TestDefinitionPublishedV1(
            version.Course.Value,
            version.Id.Value,
            version.Blueprint.PassingScore.Value,
            MaxAttempts,
            [.. version.Questions.Select(question => new TestQuestionV1(
                question.Id.Value,
                question.Chapter.Value,
                question.Type.ToV1(),
                question.Text.Value,
                [.. question.Options.Select(option => new AnswerOptionV1(
                    option.Id.Value,
                    option.Text.Value,
                    option.Correctness == Correctness.Correct))]))]);
    }

    /// <summary>The version's questions, with their solutions, as the test definition document its claim check points at (#547, docs/adr/0054): test definition V1's questions, in order.</summary>
    public static TestDefinitionContentV1 ToTestDefinitionContentV1(this CourseVersion version)
    {
        var first = version.ToTestDefinitionPublishedV1();
        return new TestDefinitionContentV1(first.CourseVersionId, first.Questions);
    }

    /// <summary>Test definition V1's fields without the questions, and the claim check on the test definition document (#547, docs/adr/0054).</summary>
    public static TestDefinitionPublishedV2 ToTestDefinitionPublishedV2(this CourseVersion version, ContentReleaseV1 questions)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(questions).IsNotNull();

        return new TestDefinitionPublishedV2(
            version.Course.Value,
            version.Id.Value,
            version.Blueprint.PassingScore.Value,
            MaxAttempts,
            questions);
    }

    public static CourseVersionRetiredV1 ToCourseVersionRetiredV1(this CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        return new CourseVersionRetiredV1(version.Course.Value, version.Id.Value);
    }

    /// <summary>
    /// The version's PDF and video chapters, in chapter order, each with the read URL signed on its file and that URL's
    /// expiry, released <see cref="FilesPerRelease"/> at a time (#554): the first release holds the first twenty, the
    /// next the next twenty, and none when the version has no file chapter. Text chapters have no file and are left out.
    /// A file chapter without a URL is a bug of the caller, which signs one per file chapter, and is refused rather than
    /// released without its file.
    /// </summary>
    public static IReadOnlyList<ChapterFilesReleasedV1> ToChapterFileReleasesV1(this CourseVersion version, IReadOnlyDictionary<ChapterId, BlobUrl> readUrls)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(readUrls).IsNotNull();

        var files = version.Chapters.Where(chapter => chapter.Kind is ChapterKind.Pdf or ChapterKind.Video).ToList();
        foreach (var chapter in files)
        {
            Ensure.That(chapter.Id.Value.ToString(), nameof(readUrls)).Satisfies(_ => readUrls.ContainsKey(chapter.Id), "Every PDF and video chapter needs a signed read URL.");
        }

        return [.. files.Chunk(FilesPerRelease).Select(chunk => new ChapterFilesReleasedV1(
            version.Id.Value,
            [.. chunk.Select(chapter => new ReleasedChapterFileV1(
                chapter.Id.Value,
                chapter.Kind.ToV1(),
                readUrls[chapter.Id].Url,
                readUrls[chapter.Id].ExpiresAt))]))];
    }

    /// <summary>
    /// The version's thumbnail, with the read URL signed on it and that URL's expiry; its type is read from the issued
    /// name's extension. A version without a thumbnail of a known type is a bug of the caller, which releases one only
    /// when it signed one, and it signs only a thumbnail of a known type.
    /// </summary>
    public static CourseThumbnailReleasedV1 ToCourseThumbnailReleasedV1(this CourseVersion version, BlobUrl readUrl)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(readUrl).IsNotNull();

        var thumbnail = version.Thumbnail ?? throw new UnreachableException($"The version {version.Id.Value} has no thumbnail to release.");
        var type = ThumbnailUploads.TypeOf(thumbnail).Match(known => known, () => throw new UnreachableException($"The thumbnail '{thumbnail.Value}' was signed though it has no thumbnail's extension."));
        return new CourseThumbnailReleasedV1(version.Id.Value, type.ToV1(), readUrl.Url, readUrl.ExpiresAt);
    }

    private static ThumbnailTypeV1 ToV1(this ThumbnailType type) => type switch
    {
        ThumbnailType.Png => ThumbnailTypeV1.Png,
        ThumbnailType.Jpeg => ThumbnailTypeV1.Jpeg,
        ThumbnailType.Webp => ThumbnailTypeV1.Webp,
        _ => throw new UnreachableException($"{type} is no thumbnail type."),
    };
}
