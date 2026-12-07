namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>
/// A passage of a published course version a search found (#616 D8). Its text is untrusted: an author wrote it.
/// </summary>
/// <param name="CourseId">The course the passage belongs to.</param>
/// <param name="CourseVersionId">The published version the passage was cut from.</param>
/// <param name="ChapterId">The chapter the passage was cut from.</param>
/// <param name="CourseTitle">The course's title as it is now.</param>
/// <param name="ChapterTitle">The chapter's title as it is now.</param>
/// <param name="Text">The passage: a header line naming the course and the chapter, a blank line, then the chapter's text.</param>
public sealed record EditorialCourseContentPassageDto(
    Guid CourseId,
    Guid CourseVersionId,
    Guid ChapterId,
    string CourseTitle,
    string ChapterTitle,
    string Text);
