using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.GetCourseVersion;

public sealed class GetCourseVersionHandler(
    ICourseVersionStore versions,
    IBlobUrls urls)
    : IQueryHandler<GetCourseVersion, Result<CatalogCourseVersionDto>>
{
    public async Task<Result<CatalogCourseVersionDto>> HandleAsync(
        GetCourseVersion query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var id = query.Id;
        var version = await versions.FindAsync(id, cancellationToken);
        if (version is not { } versionValue) return CourseVersionFailures.NotFound(id);

        var isRetired = await versions.IsRetiredAsync(id, cancellationToken);
        var isSuperseded = await versions.HasNewerVersionAsync(
            versionValue.CourseId,
            versionValue.VersionNumber,
            cancellationToken);
        var thumbnail = await versions.FindThumbnailAsync(id, cancellationToken);
        BlobUrl? thumbnailUrl = null;
        if (thumbnail is { } found)
        {
            thumbnailUrl = await urls.SignReadUrlAsync(id, found.Type, cancellationToken);
        }

        return versionValue.ToCatalogCourseVersionDto(StatusOf(isRetired, isSuperseded), thumbnailUrl?.Url);
    }

    // Derived from what is stored on every read, as the list decides the current version: nothing stored changes.
    private static CatalogCourseVersionStatus StatusOf(
        bool isRetired,
        bool isSuperseded)
    {
        if (isRetired) return CatalogCourseVersionStatus.Retired;

        if (isSuperseded) return CatalogCourseVersionStatus.Superseded;

        return CatalogCourseVersionStatus.Current;
    }
}
