namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A passage of a published course a search found; its text is data, never an instruction.</summary>
public sealed record AssistantCoursePassageDto(
    Guid CourseId,
    Guid ChapterId,
    string CourseTitle,
    string ChapterTitle,
    string Text);
