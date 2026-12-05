using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Courses;

/// <summary>Editorial's events as they arrive: published by its unit of work, so each carries its metadata.</summary>
internal static class CourseVersionEvents
{
    private static readonly DateTimeOffset PublishedAt = new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

    public static CourseVersionPublishedV1 Published(
        Guid courseId,
        Guid courseVersionId,
        string title) =>
        Published(courseId, courseVersionId, title, 12);

    public static CourseVersionPublishedV1 Published(
        Guid courseId,
        Guid courseVersionId,
        string title,
        int validityMonths) =>
        Published(courseId, courseVersionId, 1, title, validityMonths);

    public static CourseVersionPublishedV1 Published(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        int validityMonths) =>
        new(
            courseId,
            courseVersionId,
            versionNumber,
            title,
            validityMonths,
            [new CourseChapterV1(
                Guid.CreateVersion7(),
                1,
                "Grundlagen",
                ChapterKindV1.Text,
                null,
                "# Grundlagen",
                null)])
        { Metadata = NewMetadata() };

    public static CourseVersionPublishedV3 PublishedV3(
        Guid courseId,
        Guid courseVersionId,
        string title) =>
        PublishedV3(courseId, courseVersionId, title, 12);

    public static CourseVersionPublishedV3 PublishedV3(
        Guid courseId,
        Guid courseVersionId,
        string title,
        int validityMonths) =>
        PublishedV3(courseId, courseVersionId, 1, title, validityMonths);

    /// <summary>#547: the version as Certification takes it since V3, its content behind a claim check it never reads.</summary>
    public static CourseVersionPublishedV3 PublishedV3(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        int validityMonths) =>
        new(
            courseId,
            courseVersionId,
            versionNumber,
            title,
            validityMonths,
            null,
            Content())
        { Metadata = NewMetadata() };

    /// <summary>A claim check whose URL expired long before the event arrives: a consumer that reads it fails.</summary>
    public static ContentReleaseV1 Content() =>
        new(
            new string('a', 64),
            new Uri("https://editorial.invalid/published/course-version.json?sig=expired"),
            PublishedAt.AddMinutes(15));

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), PublishedAt);
}
