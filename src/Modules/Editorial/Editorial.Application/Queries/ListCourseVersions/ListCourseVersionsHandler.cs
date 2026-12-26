using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersions;

public sealed class ListCourseVersionsHandler(ICourseVersionStore versions)
    : IQueryHandler<ListCourseVersions, Result<PagedResult<EditorialCourseVersionSummaryDto>>>
{
    public async Task<Result<PagedResult<EditorialCourseVersionSummaryDto>>> HandleAsync(
        ListCourseVersions query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return await versions.ListAsync(query.Status, query.Page, query.PageSize, cancellationToken);
    }
}
