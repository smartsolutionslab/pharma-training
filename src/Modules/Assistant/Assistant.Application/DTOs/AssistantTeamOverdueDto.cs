namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// A pharmacy team's overdue courses, read from a page of Compliance's matrix (#616 D11): how many of the team's
/// assignments are overdue, of how many, and the page's members who have at least one overdue course. A member on the
/// page without one is left out of <see cref="Members"/>' items, so only names of members with overdue courses reach the
/// model, but <see cref="Members"/>' total, page and page size stay the matrix's: the total counts every member of the team.
/// </summary>
public sealed record AssistantTeamOverdueDto(
    int OverdueAssignments,
    int Assignments,
    PagedResult<AssistantOverdueMemberDto> Members);
