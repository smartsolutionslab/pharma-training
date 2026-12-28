namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>Editorial's <c>CourseVersionPublishedV3</c> as it is sent (#547).</summary>
internal sealed record PublishedEvent(
    Guid CourseId,
    Guid CourseVersionId,
    int VersionNumber,
    string Title,
    int ValidityMonths,
    IReadOnlyList<SentChapter> Chapters,
    EventMetadata Metadata);
