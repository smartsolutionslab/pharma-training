namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A course of the catalog; its version, description and thumbnail's signed URL are not read.</summary>
internal sealed record CourseAnswer(
    Guid CourseId,
    string Title);
