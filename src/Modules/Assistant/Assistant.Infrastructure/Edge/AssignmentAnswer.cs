namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>An assignment of the caller; its thumbnail's signed URL and its description are not read.</summary>
internal sealed record AssignmentAnswer(
    Guid CourseId,
    string CourseTitle,
    string State,
    DateOnly DueDate);
