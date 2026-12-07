namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A course a team member has overdue, and the date it was due.</summary>
public sealed record AssistantOverdueCourseDto(
    Guid CourseId,
    string CourseTitle,
    DateOnly DueDate);
