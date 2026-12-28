using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersionReturns;

public sealed class ListCourseVersionReturnsHandler(ICourseVersionStore versions)
    : IQueryHandler<ListCourseVersionReturns, Result<PagedResult<EditorialCourseVersionReturnDto>>>
{
    public async Task<Result<PagedResult<EditorialCourseVersionReturnDto>>> HandleAsync(
        ListCourseVersionReturns query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var page = await versions.ListReturnsAsync(query.Version, query.Page, query.PageSize, cancellationToken);
        if (page is null) return CourseVersionFailures.NotFound(query.Version);

        return page;
    }
}
