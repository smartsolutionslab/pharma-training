namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A column of the matrix: the course and its title.</summary>
internal sealed record MatrixCourseAnswer(
    Guid CourseId,
    string Title);
