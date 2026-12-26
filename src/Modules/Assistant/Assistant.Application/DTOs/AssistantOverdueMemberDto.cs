namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// A team member with overdue courses, by name only: the model needs a name, never an id. An erased person (#115) has
/// none.
/// </summary>
public sealed record AssistantOverdueMemberDto(
    string? Name,
    IReadOnlyList<AssistantOverdueCourseDto> Courses);
