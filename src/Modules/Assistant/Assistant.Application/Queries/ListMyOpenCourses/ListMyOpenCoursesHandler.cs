using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;

/// <summary>
/// Answers Compliance's page of the caller's open courses as it came; Compliance checks the pharmacy. Sent in an
/// agent's run that <see cref="AssistantRun"/> records, it first refuses a pharmacy other than the one the run
/// selected, or any when it selected none, before Compliance is asked (#684).
/// </summary>
public sealed class ListMyOpenCoursesHandler(
    AssistantRun run,
    IMyAssignments myAssignments)
    : IQueryHandler<ListMyOpenCourses, Result<PagedResult<AssistantOpenCourseDto>, ApiError>>
{
    public async Task<Result<PagedResult<AssistantOpenCourseDto>, ApiError>> HandleAsync(
        ListMyOpenCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (!run.Allows(query.Pharmacy)) return Failure(AssistantFailures.NotTheSelectedPharmacy());

        return await myAssignments.ListOpenCoursesAsync(
            query.Pharmacy,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}
