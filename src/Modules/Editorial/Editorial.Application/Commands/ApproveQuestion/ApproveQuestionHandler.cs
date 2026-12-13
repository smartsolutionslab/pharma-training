using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApproveQuestion;

/// <summary>
/// Approves a question under the approver's id and display name; an approver Editorial has erased (#115) is recorded under
/// their id alone.
/// </summary>
public sealed class ApproveQuestionHandler(
    ICourseVersionStore versions,
    IErasedPersonStore erased,
    IEditorialUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<ApproveQuestion, Result<Unit, ApiError>>
{
    private readonly IErasedPersonStore erased = erased;

    public async Task<Result<Unit, ApiError>> HandleAsync(
        ApproveQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => ApproveAsync(version, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result<Unit, ApiError>> ApproveAsync(
        CourseVersion version,
        ApproveQuestion command,
        CancellationToken cancellationToken)
    {
        // Held until the commit, as the erasure holds them, so the name is either forgotten after this approval or not
        // stored at all: an erased approver's account and token can outlive their erasure (#115). Held after the load,
        // which reads in a snapshot transaction of its own; the hold begins the transaction the commit ends.
        await erased.HoldAsync(command.Approver, cancellationToken);
        var name = await erased.IsErasedAsync(command.Approver, cancellationToken) ? null : command.ApproverName;

        var approved = version.ApproveQuestion(
            command.Question,
            command.Approver,
            name,
            Timestamp.From(time.GetUtcNow()));
        return approved.MapError(error => CourseVersionFailures.From(error));
    }
}
