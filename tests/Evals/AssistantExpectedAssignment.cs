namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// What an assigning example asks for (#616 T23): the course by the catalog's exact title, the learners by the names the
/// user gave, and the due date.
/// </summary>
public sealed record AssistantExpectedAssignment(
    string CourseTitle,
    IReadOnlyList<string> Learners,
    DateOnly DueDate);
