using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveThumbnail;

public sealed class RemoveThumbnailHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<RemoveThumbnail, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RemoveThumbnail command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.RemoveThumbnail().WithApiErrors(),
            cancellationToken);
    }
}
