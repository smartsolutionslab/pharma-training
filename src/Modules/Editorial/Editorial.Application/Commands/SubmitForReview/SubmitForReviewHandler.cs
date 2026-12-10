using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SubmitForReview;

public sealed class SubmitForReviewHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<SubmitForReview, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        SubmitForReview command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version.SubmitForReview(command.Editor).MapError(error => CourseVersionFailures.From(error)),
            cancellationToken);
    }
}
