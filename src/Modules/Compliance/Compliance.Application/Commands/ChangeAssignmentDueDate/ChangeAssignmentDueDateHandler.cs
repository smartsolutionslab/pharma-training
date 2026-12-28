using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.ChangeAssignmentDueDate;

/// <summary>
/// Changes an assignment's due date once the caller may assign courses in the pharmacy (docs/adr/0003). The new day
/// obeys the rules of assigning: not before today in Germany (422, the assignment's own check) and not more than
/// <see cref="DueDate.MaximumYearsAhead"/> years ahead (400). The assignment keeps the change in its history; the
/// same day again changes nothing. A save that lost a race saves nothing and is told so (docs/adr/0002). Nothing is
/// announced to other modules.
/// </summary>
public sealed partial class ChangeAssignmentDueDateHandler(
    IMemberStore members,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<ChangeAssignmentDueDateHandler> logger)
    : ICommandHandler<ChangeAssignmentDueDate, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        ChangeAssignmentDueDate command,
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
            CurrentMembership => await FindAndChangeAsync(command, cancellationToken),
        };
    }

    private async Task<Result<Unit>> FindAndChangeAsync(
        ChangeAssignmentDueDate command,
        CancellationToken cancellationToken)
    {
        var now = Timestamp.From(time.GetUtcNow());
        if (command.DueDate.IsTooFarFrom(now.DayInGermany()))
        {
            return AssignmentFailures.From(AssignmentErrors.DueDateTooFar(command.DueDate));
        }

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
            Unit => await ChangeAsync(assignment, command, now, cancellationToken),
        };
    }

    private async Task<Result<Unit>> ChangeAsync(
        Assignment assignment,
        ChangeAssignmentDueDate command,
        Timestamp now,
        CancellationToken cancellationToken)
    {
        var sameDueDate = assignment.DueDate == command.DueDate;
        var changed = assignment.ChangeDueDate(command.DueDate, command.By, command.Reason, now);
        if (changed is AssignmentError refusal) return AssignmentFailures.From(refusal);

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return AssignmentFailures.LostRace(race);

        if (!sameDueDate)
        {
            LogDueDateChanged(logger, assignment.Id.Value, command.Pharmacy.Value);
        }

        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The due date of assignment {Assignment} in pharmacy {Pharmacy} is changed.")]
    private static partial void LogDueDateChanged(
        ILogger logger,
        Guid assignment,
        Guid pharmacy);
}
