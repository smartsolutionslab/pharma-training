using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetCourseDescription;

public sealed class SetCourseDescriptionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<SetCourseDescription, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        SetCourseDescription command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.Describe(command.Description).MapError(error => CourseVersionFailures.From(error)),
            cancellationToken);
    }
}
