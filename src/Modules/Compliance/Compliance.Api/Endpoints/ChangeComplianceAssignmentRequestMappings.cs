using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.ChangeAssignmentDueDate;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>
/// The change request as the command that moves the due date. A missing due date and a reason no change reason is the
/// endpoint refuses first, each with its own code; what is left is thrown by its factory's guard.
/// </summary>
public static class ChangeComplianceAssignmentRequestMappings
{
    extension(ChangeComplianceAssignmentRequest request)
    {
        public bool TryToChangeReason([NotNullWhen(true)] out ChangeReason? changeReason) =>
            ChangeReason.TryFrom(request.Reason, out changeReason);

        public ChangeAssignmentDueDate ToChangeAssignmentDueDate(
            PharmacyIdentifier pharmacy,
            AssignmentIdentifier assignment,
            ChangeReason? reason,
            ComplianceCaller caller)
        {
            Ensure.That(request).IsNotNull();

            var dueDate = request.DueDate
                ?? throw new InvalidOperationException("The endpoint refuses a body without a due date first.");
            return new ChangeAssignmentDueDate(
                pharmacy,
                assignment,
                DueDate.From(dueDate),
                reason,
                caller.ToPersonIdentifier());
        }
    }
}
