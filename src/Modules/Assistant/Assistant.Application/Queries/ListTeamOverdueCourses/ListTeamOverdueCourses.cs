using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;

/// <summary>
/// A page of a pharmacy team's members with their overdue courses (#616 D11): the assistant's tool
/// <c>list_team_overdue_courses</c>, read from Compliance's matrix as the caller. The pharmacy is no person, so the
/// model fills it; Compliance refuses a pharmacy whose team the caller may not view. In an agent's run that
/// <see cref="AssistantRun"/> records, it must be the pharmacy the run selected (#684); sent from the endpoint, it may
/// be any.
/// </summary>
public sealed record ListTeamOverdueCourses(
    PharmacyIdentifier Pharmacy,
    Page Page,
    PageSize PageSize) : IQuery<Result<AssistantTeamOverdueDto>>;
