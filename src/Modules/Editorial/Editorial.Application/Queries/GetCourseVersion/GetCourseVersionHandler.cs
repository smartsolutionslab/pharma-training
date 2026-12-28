using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;

/// <summary>
/// Reads one version, with a fifteen-minute read URL on its thumbnail (#503), signed as an attachment of the image's type
/// so the editor's form shows a preview; a version without one signs nothing.
/// </summary>
public sealed class GetCourseVersionHandler(
    ICourseVersionStore versions,
    IBlobUrls urls,
    ILogger<GetCourseVersionHandler> logger)
    : IQueryHandler<GetCourseVersion, Result<EditorialCourseVersionDto>>
{
    public async Task<Result<EditorialCourseVersionDto>> HandleAsync(
        GetCourseVersion query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Id == Guid.Empty) return CourseVersionFailures.NotFound(query.Id);

        var id = CourseVersionIdentifier.From(query.Id);
        if (await versions.FindDtoAsync(id, cancellationToken) is not var (version, thumbnail))
        {
            return CourseVersionFailures.NotFound(query.Id);
        }

        var thumbnailUrl = await urls.SignThumbnailReadUrlAsync(id, thumbnail, logger, cancellationToken);
        return version.WithThumbnailUrl(thumbnailUrl?.Url);
    }
}
