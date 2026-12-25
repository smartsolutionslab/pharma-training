using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="AssignmentFollowUpRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class AssignmentFollowUpRequestedV1Mappings
{
    extension(AssignmentFollowUpRequestedV1 message)
    {
        public AssignmentId ToAssignmentId() => AssignmentId.From(message.AssignmentId);
    }
}
