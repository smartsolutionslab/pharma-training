using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;

/// <summary>
/// Checks the version before the storage is asked, as a file chapter is checked: a version that takes no upload needs no
/// look at a blob. The blob is then accepted by <see cref="ThumbnailUploads.AcceptAsync"/> before the version records it.
/// </summary>
public sealed class SetThumbnailHandler(ICourseVersionStore versions, IEditorialUnitOfWork unitOfWork, IStoredBlobs blobs)
    : ICommandHandler<SetThumbnail, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(SetThumbnail command, CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await versions.FindForUpdateAsync(command.Version, cancellationToken);
        if (!found.HasValue)
        {
            return Failure(CourseVersionFailures.NotFound(command.Version.Value));
        }

        var accepts = found.Value.AcceptsUploads();
        if (accepts.IsFailure)
        {
            return Failure(CourseVersionFailures.From(accepts.Error));
        }

        var accepted = await ThumbnailUploads.AcceptAsync(blobs, command.File, command.Version, cancellationToken);
        if (accepted.IsFailure)
        {
            return Failure(accepted.Error);
        }

        var changed = found.Value.SetThumbnail(command.File);
        if (changed.IsFailure)
        {
            return Failure(CourseVersionFailures.From(changed.Error));
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return Failure(CourseVersionFailures.LostRace(saved.Error, command.Version.Value));
        }

        return Success(Unit.Value);
    }
}
