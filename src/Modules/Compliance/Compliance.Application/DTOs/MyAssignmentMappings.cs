using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListMyAssignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

public static class MyAssignmentMappings
{
    extension(MyAssignment assignment)
    {
        /// <summary>
        /// The row on the learner's dashboard; without a version to open there is nothing to continue.
        /// <paramref name="thumbnailUrl"/> is the URL the handler signed for the latest version's thumbnail, if any.
        /// </summary>
        public ComplianceMyAssignmentDto ToDto(Uri? thumbnailUrl)
        {
            Ensure.That(assignment).IsNotNull();

            return new ComplianceMyAssignmentDto(
                assignment.Assignment.Id.Value,
                assignment.Assignment.Course.Value,
                assignment.Title.Value,
                assignment.State.ToDto(),
                assignment.Assignment.DueDate.Value,
                assignment.Start?.Version.Value,
                assignment.Start?.Kind == CourseStartKind.Resume,
                assignment.Description?.Value,
                thumbnailUrl);
        }
    }
}
