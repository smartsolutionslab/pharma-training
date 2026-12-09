using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;

/// <summary>
/// Answers Compliance's page of the team's overdue courses as it came; Compliance checks the pharmacy. Sent in an
/// agent's run that <see cref="AssistantRun"/> records, it first refuses a pharmacy other than the one the run
/// selected, or any when it selected none, before Compliance is asked (#684).
/// </summary>
public sealed class ListTeamOverdueCoursesHandler(
    AssistantRun run,
    ITeamCompliance teamCompliance)
    : IQueryHandler<ListTeamOverdueCourses, Result<AssistantTeamOverdueDto, ApiError>>
{
    public async Task<Result<AssistantTeamOverdueDto, ApiError>> HandleAsync(
        ListTeamOverdueCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (!run.Allows(query.Pharmacy)) return Failure(AssistantFailures.NotTheSelectedPharmacy());

        return await teamCompliance.ListOverdueCoursesAsync(
            query.Pharmacy,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}
