namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A column of the matrix: the course and its title.</summary>
[HoldsPrimitives("Compliance's JSON for a column of the matrix; MatrixAnswerMappings reads it.")]
internal sealed record MatrixCourseAnswer(
    Guid CourseId,
    string Title);
