using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.IntegrationEvents;

/// <summary>How the module's domain events are announced to other modules; pure, no I/O.</summary>
public static class ComplianceIntegrationEventMappings
{
    extension(CourseAssigned assigned)
    {
        public CourseAssignedV1 ToIntegrationEvent()
        {
            Ensure.That(assigned).IsNotNull();

            return new CourseAssignedV1(
                assigned.Assignment.Value,
                assigned.Learner.Value,
                assigned.Pharmacy.Value,
                assigned.Course.Value,
                assigned.DueDate.Value);
        }
    }

    extension(AssignmentCompleted completed)
    {
        /// <summary>Late when the completion's day in Germany lies after the due date, as the dashboard's CompletedLate.</summary>
        public AssignmentCompletedV1 ToIntegrationEvent()
        {
            Ensure.That(completed).IsNotNull();

            return new AssignmentCompletedV1(
                completed.Assignment.Value,
                completed.Learner.Value,
                completed.Pharmacy.Value,
                completed.Course.Value,
                completed.Certificate.Value,
                completed.CompletedAt.Value,
                completed.DueDate.IsMissedBy(completed.CompletedAt));
        }

        /// <summary>Compliance's own request for the follow-up of the completed assignment; it carries the id only.</summary>
        public AssignmentFollowUpRequestedV1 ToFollowUpRequest()
        {
            Ensure.That(completed).IsNotNull();

            return new AssignmentFollowUpRequestedV1(completed.Assignment.Value);
        }
    }
}
