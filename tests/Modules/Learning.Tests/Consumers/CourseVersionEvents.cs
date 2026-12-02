using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;

/// <summary>
/// Editorial's <see cref="CourseVersionPublishedV1"/> and <see cref="CourseVersionRetiredV1"/> as they arrive: published by
/// its unit of work, so each carries its metadata.
/// </summary>
internal static class CourseVersionEvents
{
    private static readonly DateTimeOffset PublishedAt = new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

    public static CourseVersionPublishedV1 Published(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        IReadOnlyList<CourseChapterV1> chapters) =>
        new(
            courseId,
            courseVersionId,
            versionNumber,
            "Kühlkette in der Apotheke",
            24,
            chapters)
        { Metadata = new EventMetadata(Guid.CreateVersion7(), PublishedAt) };

    /// <summary>#547: the version as Learning takes it since V3, its chapters by claim check: <paramref name="content"/> names the document.</summary>
    public static CourseVersionPublishedV3 PublishedV3(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        ContentReleaseV1 content) =>
        new(
            courseId,
            courseVersionId,
            versionNumber,
            "Kühlkette in der Apotheke",
            24,
            null,
            content)
        { Metadata = new EventMetadata(Guid.CreateVersion7(), PublishedAt) };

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
        new(courseId, courseVersionId) { Metadata = new EventMetadata(Guid.CreateVersion7(), PublishedAt) };

    public static CourseChapterV1 Text(int position) => new(
        Guid.CreateVersion7(),
        position,
        "Grundlagen",
        ChapterKindV1.Text,
        null,
        "# Grundlagen",
        null);

    public static CourseChapterV1 Pdf(int position) => new(
        Guid.CreateVersion7(),
        position,
        "Handbuch",
        ChapterKindV1.Pdf,
        null,
        null,
        "chapters/handbuch.pdf");

    public static CourseChapterV1 Video(
        int position,
        int seconds) => new(
            Guid.CreateVersion7(),
            position,
            "Film",
            ChapterKindV1.Video,
            seconds,
            null,
            "chapters/film.mp4");
}
