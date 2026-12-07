namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A course of the catalog as the model may name it: never its description or its thumbnail's signed URL.</summary>
public sealed record AssistantCourseDto(
    Guid CourseId,
    string Title);
