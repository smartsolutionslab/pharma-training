using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.ListCourses;

public sealed class ListCoursesHandler(
    ICourseVersionStore versions,
    IBlobUrls urls)
    : IQueryHandler<ListCourses, Result<PagedResult<CatalogCourseDto>>>
{
    public async Task<Result<PagedResult<CatalogCourseDto>>> HandleAsync(
        ListCourses query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var page = await versions.ListCurrentAsync(query.Page, query.PageSize, cancellationToken);
        Dictionary<CourseVersionIdentifier, BlobUrl> thumbnailUrls = [];
        if (page.Items.Count > 0)
        {
            // One lookup for the page, and a URL signed only for a version whose copy is recorded: a row means the copy is there.
            var thumbnails = await versions.FindThumbnailsAsync(
                [.. page.Items.Select(version => version.Id)],
                cancellationToken);
            foreach (var thumbnail in thumbnails)
            {
                thumbnailUrls[thumbnail.Id] = await urls.SignReadUrlAsync(
                    thumbnail.Id,
                    thumbnail.Type,
                    cancellationToken);
            }
        }

        var dtos = new PagedResult<CatalogCourseDto>(
            [.. page.Items.Select(version => version.ToCatalogCourseDto(thumbnailUrls.GetValueOrDefault(version.Id)?.Url))],
            page.TotalCount,
            page.Page,
            page.PageSize);
        return dtos;
    }
}
