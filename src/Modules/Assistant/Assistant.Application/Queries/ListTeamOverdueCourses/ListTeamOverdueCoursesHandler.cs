using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;

/// <summary>Answers Compliance's page of the team's overdue courses as it came; Compliance checks the pharmacy.</summary>
public sealed class ListTeamOverdueCoursesHandler(ITeamCompliance teamCompliance)
    : IQueryHandler<ListTeamOverdueCourses, Result<AssistantTeamOverdueDto, ApiError>>
{
    public async Task<Result<AssistantTeamOverdueDto, ApiError>> HandleAsync(
        ListTeamOverdueCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return await teamCompliance.ListOverdueCoursesAsync(
            query.Pharmacy,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}
