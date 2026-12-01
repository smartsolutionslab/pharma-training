using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

/// <summary>Editorial's events as they arrive: published by its unit of work, so each carries its metadata.</summary>
internal static class CourseVersionEvents
{
    private static readonly DateTimeOffset PublishedAt = new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

    /// <summary>#509: the version as Compliance takes it since V2, with the course's description, none unless given.</summary>
    public static CourseVersionPublishedV2 PublishedV2(Guid courseId, Guid courseVersionId, int versionNumber, string title, string? description = null) =>
        PublishedV2(courseId, courseVersionId, versionNumber, title, 24, description);

    public static CourseVersionPublishedV2 PublishedV2(Guid courseId, Guid courseVersionId, int versionNumber, string title, int validityMonths, string? description = null) =>
        new(courseId, courseVersionId, versionNumber, title, validityMonths, [new CourseChapterV1(Guid.CreateVersion7(), 1, "Grundlagen", ChapterKindV1.Text, null, "# Grundlagen", null)], description) { Metadata = NewMetadata() };

    public static CourseVersionRetiredV1 Retired(Guid courseId, Guid courseVersionId) =>
        new(courseId, courseVersionId) { Metadata = NewMetadata() };

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), PublishedAt);
}
