namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// What to assign in a pharmacy (#616 D20): the course by its title, the learners by their names, the due date and, if
/// the course recurs, every how many months.
/// </summary>
public sealed record AssistantAssignCourseRequest(
    string? CourseTitle,
    IReadOnlyList<string>? Learners,
    DateOnly? DueDate,
    int? RecurrenceMonths);
