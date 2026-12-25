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
public sealed class ChangeAssignmentDueDateHandler(
    IMemberStore members,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<ChangeAssignmentDueDate, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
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
        if (access is ApiError error) return error;

        var now = Timestamp.From(time.GetUtcNow());
        if (command.DueDate.IsTooFarFrom(now.DayInGermany()))
        {
            return AssignmentFailures.From(AssignmentErrors.DueDateTooFar(command.DueDate));
        }

        var found = await assignments.FindInPharmacyAsync(command.Pharmacy, command.Assignment, cancellationToken);
        if (found is not { } foundValue) return AssignmentFailures.AssignmentNotFound(command.Assignment.Value);

        var mayManage = await ComplianceAccess.MayManageAsync(
            members,
            foundValue,
            command.By,
            command.Pharmacy,
            cancellationToken);
        if (mayManage is ApiError mayManageError) return mayManageError;

        var changed = foundValue.ChangeDueDate(command.DueDate, command.By, command.Reason, now);
        if (changed.IsFailure) return AssignmentFailures.From(changed.Error);

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure) return AssignmentFailures.LostRace(saved.Error);

        return Unit.Value;
    }
}
