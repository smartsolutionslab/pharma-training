using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveChapter;

public sealed class RemoveChapterHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<RemoveChapter, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RemoveChapter command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.RemoveChapter(command.Chapter).WithApiErrors(),
            cancellationToken);
    }
}
