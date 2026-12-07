using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;

/// <summary>Answers Compliance's page of the caller's open courses as it came; Compliance checks the pharmacy.</summary>
public sealed class ListMyOpenCoursesHandler(IMyAssignments myAssignments)
    : IQueryHandler<ListMyOpenCourses, Result<PagedResult<AssistantOpenCourseDto>, ApiError>>
{
    public async Task<Result<PagedResult<AssistantOpenCourseDto>, ApiError>> HandleAsync(
        ListMyOpenCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return await myAssignments.ListOpenCoursesAsync(
            query.Pharmacy,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}
