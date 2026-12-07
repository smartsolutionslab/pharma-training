namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// What assigning a course did (#616 D20): the course's title as the catalog holds it, the due date, and the learners
/// assigned and refused, each by the name the user gave; never a person id.
/// </summary>
public sealed record AssistantCourseAssignmentDto(
    string CourseTitle,
    DateOnly DueDate,
    IReadOnlyList<string> Assigned,
    IReadOnlyList<AssistantRefusedLearnerDto> Refused);
