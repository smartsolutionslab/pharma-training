using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.CancelAssignment;

/// <summary>
/// Withdraws an open or in-progress assignment once the caller may assign courses in the pharmacy (docs/adr/0003): it is
/// cancelled with a history entry by the caller and the fixed reason <see cref="ChangeReason.Withdrawn"/>. Withdrawing a
/// cancelled one again changes nothing; a completed one is refused (409). A save that lost a race saves nothing and is
/// told so (docs/adr/0002). Nothing is announced to other modules.
/// </summary>
public sealed partial class CancelAssignmentHandler(
    IMemberStore members,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<CancelAssignmentHandler> logger)
    : ICommandHandler<CancelAssignment, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        CancelAssignment command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var access = await ComplianceAccess.RequireAsync(
            members,
            command.By,
            command.Pharmacy,
            Capability.AssignCourses,
            cancellationToken);
        return access switch
        {
            ApiError error => error,
            CurrentMembership => await FindAndCancelAsync(command, cancellationToken),
        };
    }

    private async Task<Result<Unit>> FindAndCancelAsync(
        CancelAssignment command,
        CancellationToken cancellationToken)
    {
        var found = await assignments.FindInPharmacyAsync(command.Pharmacy, command.Assignment, cancellationToken);
        if (found is not { } assignment) return AssignmentFailures.AssignmentNotFound(command.Assignment);

        var mayManage = await ComplianceAccess.MayManageAsync(
            members,
            assignment,
            command.By,
            command.Pharmacy,
            cancellationToken);
        return mayManage switch
        {
            ApiError error => error,
            Unit => await CancelAsync(assignment, command, cancellationToken),
        };
    }

    private async Task<Result<Unit>> CancelAsync(
        Assignment assignment,
        CancelAssignment command,
        CancellationToken cancellationToken)
    {
        var alreadyCancelled = assignment.Status == AssignmentStatus.Cancelled;
        var cancelled = assignment.Cancel(command.By, ChangeReason.Withdrawn, Timestamp.From(time.GetUtcNow()));
        if (cancelled is AssignmentError refusal) return AssignmentFailures.From(refusal);

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return AssignmentFailures.LostRace(race);

        if (!alreadyCancelled)
        {
            LogCancelled(logger, assignment.Id.Value, command.Pharmacy.Value);
        }

        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Assignment {Assignment} in pharmacy {Pharmacy} is cancelled.")]
    private static partial void LogCancelled(
        ILogger logger,
        Guid assignment,
        Guid pharmacy);
}
