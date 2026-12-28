namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A course of the catalog; its version, description and thumbnail's signed URL are not read.</summary>
[HoldsPrimitives("Catalog's JSON for a course; CourseAnswerMappings reads it.")]
internal sealed record CourseAnswer(
    Guid CourseId,
    string Title);
