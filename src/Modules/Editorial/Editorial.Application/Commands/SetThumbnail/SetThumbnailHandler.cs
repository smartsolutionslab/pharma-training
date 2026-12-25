using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;

/// <summary>
/// Checks the version before the storage is asked, as a file chapter is checked: a version that takes no upload needs no
/// look at a blob. The blob is then accepted by <see cref="ThumbnailUploads.AcceptAsync"/> before the version records it.
/// </summary>
public sealed class SetThumbnailHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IStoredBlobs blobs)
    : ICommandHandler<SetThumbnail, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        SetThumbnail command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => SetAsync(version, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result<Unit, ApiError>> SetAsync(
        CourseVersion version,
        SetThumbnail command,
        CancellationToken cancellationToken)
    {
        var accepts = version.AcceptsUploads();
        if (accepts is DomainError acceptsError) return CourseVersionFailures.From(acceptsError);

        var accepted = await ThumbnailUploads.AcceptAsync(blobs, command.File, command.Version, cancellationToken);
        if (accepted is ApiError acceptedError) return acceptedError;

        return version.SetThumbnail(command.File).MapError(error => CourseVersionFailures.From(error));
    }
}
