using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>Editorial's events as they arrive: published by its unit of work, so each carries its metadata.</summary>
internal static class CourseVersionEvents
{
    private static readonly DateTimeOffset PublishedAt = new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A text, a video and a PDF chapter, in that order of position but not of the list.</summary>
    public static IReadOnlyList<CourseChapterV1> ThreeChapters() =>
    [
        new CourseChapterV1(Guid.CreateVersion7(), 2, "Lagerung", ChapterKindV1.Video, 420, null, "blobs/lagerung.mp4"),
        new CourseChapterV1(
            Guid.CreateVersion7(),
            1,
            "Grundlagen",
            ChapterKindV1.Text,
            null,
            "# Grundlagen\n\nKühlkette **immer** einhalten.",
            null),
        new CourseChapterV1(
            Guid.CreateVersion7(),
            3,
            "Checkliste",
            ChapterKindV1.Pdf,
            null,
            null,
            "blobs/checkliste.pdf"),
    ];

    /// <summary>#509: the version as Catalog takes it since V2, with the course's description, none unless given.</summary>
    public static CourseVersionPublishedV2 PublishedV2(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        string? description = null) =>
        PublishedV2(courseId, courseVersionId, versionNumber, title, ThreeChapters(), description);

    public static CourseVersionPublishedV2 PublishedV2(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        IReadOnlyList<CourseChapterV1> chapters,
        string? description = null) =>
        new(courseId, courseVersionId, versionNumber, title, 24, chapters, description) { Metadata = NewMetadata() };

    /// <summary>
    /// #547: the version as Catalog takes it since V3, its chapters by claim check: <paramref name="content"/> names the
    /// document, which the test serves itself.
    /// </summary>
    public static CourseVersionPublishedV3 PublishedV3(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        ContentReleaseV1 content,
        string? description = null) =>
        new(courseId, courseVersionId, versionNumber, title, 24, description, content) { Metadata = NewMetadata() };

    /// <summary>#547: a claim check on <paramref name="document"/>'s bytes, with a read URL of its own that expires at <paramref name="expiresAt"/>.</summary>
    public static ContentReleaseV1 Release(
        byte[] document,
        DateTimeOffset expiresAt) =>
        new(
            ContentDocuments.Sha256Of(document),
            new Uri($"https://storage.example/editorial-blobs/content-{Guid.CreateVersion7():N}.json?sig=signed"),
            expiresAt);

    public static CourseVersionRetiredV1 Retired(
        Guid courseId,
        Guid courseVersionId) =>
        new(courseId, courseVersionId) { Metadata = NewMetadata() };

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), PublishedAt);
}
