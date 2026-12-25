using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReorderChapters;

public sealed class ReorderChaptersHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<ReorderChapters, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        ReorderChapters command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.ReorderChapters(command.Order).WithApiErrors(),
            cancellationToken);
    }
}
