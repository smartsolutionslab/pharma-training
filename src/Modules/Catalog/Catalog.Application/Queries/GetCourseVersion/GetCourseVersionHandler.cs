using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.GetCourseVersion;

public sealed class GetCourseVersionHandler(
    ICourseVersionStore versions,
    IBlobUrls urls)
    : IQueryHandler<GetCourseVersion, Result<CatalogCourseVersionDto, ApiError>>
{
    public async Task<Result<CatalogCourseVersionDto, ApiError>> HandleAsync(
        GetCourseVersion query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Id == Guid.Empty) return Failure(CourseVersionFailures.NotFound(query.Id));

        var id = CourseVersionIdentifier.From(query.Id);
        var version = await versions.FindAsync(id, cancellationToken);
        if (!version.HasValue) return Failure(CourseVersionFailures.NotFound(query.Id));

        var isRetired = await versions.IsRetiredAsync(id, cancellationToken);
        var isSuperseded = await versions.HasNewerVersionAsync(
            version.Value.CourseId,
            version.Value.VersionNumber,
            cancellationToken);
        var thumbnail = await versions.FindThumbnailAsync(query.Id, cancellationToken);
        Uri? thumbnailUrl = null;
        if (thumbnail.HasValue)
        {
            thumbnailUrl = await urls.SignReadUrlAsync(query.Id, thumbnail.Value.Type, cancellationToken);
        }

        return Success(version.Value.ToCatalogCourseVersionDto(StatusOf(isRetired, isSuperseded), thumbnailUrl));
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
