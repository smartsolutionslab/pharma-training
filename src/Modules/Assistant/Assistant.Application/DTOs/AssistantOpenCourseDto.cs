namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>An open course of the caller: never its thumbnail's signed URL, which must not reach the model.</summary>
public sealed record AssistantOpenCourseDto(
    Guid CourseId,
    string CourseTitle,
    AssistantAssignmentState State,
    DateOnly DueDate);
