using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveQuestion;

public sealed class RemoveQuestionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<RemoveQuestion, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RemoveQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.RemoveQuestion(command.Question).WithApiErrors(),
            cancellationToken);
    }
}
