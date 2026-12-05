using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;

/// <summary>
/// Reads one version, with a fifteen-minute read URL on its thumbnail (#503), signed as an attachment of the image's type
/// so the editor's form shows a preview; a version without one signs nothing.
/// </summary>
public sealed class GetCourseVersionHandler(
    ICourseVersionStore versions,
    IBlobUrls urls,
    ILogger<GetCourseVersionHandler>? logger = null)
    : IQueryHandler<GetCourseVersion, Result<EditorialCourseVersionDto, ApiError>>
{
    public async Task<Result<EditorialCourseVersionDto, ApiError>> HandleAsync(
        GetCourseVersion query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Id == Guid.Empty) return Failure(CourseVersionFailures.NotFound(query.Id));

        var version = await versions.FindAsync(CourseVersionId.From(query.Id), cancellationToken);
        if (!version.HasValue) return Failure(CourseVersionFailures.NotFound(query.Id));

        var thumbnailUrl = await urls.SignThumbnailReadUrlAsync(
            version.Value,
            logger ?? NullLogger<GetCourseVersionHandler>.Instance,
            cancellationToken);
        return Success(version.Value.ToDto(thumbnailUrl.Match<Uri?>(signed => signed.Url, () => null)));
    }
}
