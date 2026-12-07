using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;

/// <summary>Answers Catalog's page of courses as it came.</summary>
public sealed class ListCoursesHandler(ICourseCatalog courseCatalog)
    : IQueryHandler<ListCourses, Result<PagedResult<AssistantCourseDto>, ApiError>>
{
    public async Task<Result<PagedResult<AssistantCourseDto>, ApiError>> HandleAsync(
        ListCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return await courseCatalog.ListCoursesAsync(
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}
