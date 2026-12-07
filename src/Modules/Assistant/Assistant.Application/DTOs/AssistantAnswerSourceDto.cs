namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A chapter of a published course one of the run's searches found (#616 D13).</summary>
public sealed record AssistantAnswerSourceDto(
    Guid CourseId,
    Guid ChapterId,
    string CourseTitle,
    string ChapterTitle);
