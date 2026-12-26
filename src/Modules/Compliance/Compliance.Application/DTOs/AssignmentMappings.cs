using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

public static class AssignmentMappings
{
    extension(Assignment assignment)
    {
        public ComplianceAssignmentDto ToDto()
        {
            Ensure.That(assignment).IsNotNull();

            return new ComplianceAssignmentDto(
                assignment.Id.Value,
                assignment.Pharmacy.Value,
                assignment.Learner.Value,
                assignment.Course.Value,
                assignment.DueDate.Value,
                assignment.Recurrence?.Value,
                assignment.AssignedBy.Value,
                assignment.AssignedAt.Value,
                assignment.Status.ToDto(),
                assignment.StartedAt?.Value,
                assignment.Completion is CompletedWith completed ? completed.At.Value : null,
                [.. assignment.History.Select(change => change.ToDto(assignment.Learner))]);
        }
    }
}
