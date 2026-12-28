using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// A passage of a published course version a search found (#616 D7), with the course's and the chapter's title as they
/// are now. Its text is untrusted: an author wrote it, so it reaches a model only as delimited data.
/// </summary>
public sealed record FoundCourseContent(
    CourseIdentifier Course,
    CourseVersionIdentifier Version,
    ChapterIdentifier Chapter,
    CourseTitle CourseTitle,
    ChapterTitle ChapterTitle,
    PassageText Text,
    PassageDistance Distance);
