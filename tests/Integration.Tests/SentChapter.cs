namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>A chapter of a published course version as Editorial's <c>CourseVersionPublishedV3</c> sends it.</summary>
internal sealed record SentChapter(
    Guid ChapterId,
    int Position,
    string Title,
    string Kind,
    int? VideoDurationSeconds,
    string? Text,
    string? File);
