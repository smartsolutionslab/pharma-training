using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersionReturns;

public sealed class ListCourseVersionReturnsHandler(ICourseVersionStore versions)
    : IQueryHandler<ListCourseVersionReturns, Result<PagedResult<EditorialCourseVersionReturnDto>, ApiError>>
{
    public async Task<Result<PagedResult<EditorialCourseVersionReturnDto>, ApiError>> HandleAsync(
        ListCourseVersionReturns query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Version == Guid.Empty) return CourseVersionFailures.NotFound(query.Version);

        var page = await versions.ListReturnsAsync(
            CourseVersionId.From(query.Version),
            query.Page,
            query.PageSize,
            cancellationToken);
        if (page is null) return CourseVersionFailures.NotFound(query.Version);

        var pagedResult = new PagedResult<EditorialCourseVersionReturnDto>(
            [.. page.Items.Select(record => record.ToDto())],
            page.TotalCount,
            page.Page,
            page.PageSize);
        return pagedResult;
    }
}
