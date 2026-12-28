using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

internal static class AssistantAssignCourseRequestMappings
{
    extension(AssistantAssignCourseRequest request)
    {
        /// <summary>The command in the pharmacy, or false where the body leaves out a field it needs or a learner's name.</summary>
        public bool TryToAssignCourse(
            Guid pharmacyId,
            [NotNullWhen(true)] out AssignCourse? command)
        {
            command = null;
            if (request is not { CourseTitle: { } courseTitle, Learners: { } learners, DueDate: { } dueDate })
            {
                return false;
            }

            if (learners.Any(learner => learner is null)) return false;

            command = new AssignCourse(
                PharmacyIdentifier.From(pharmacyId),
                CourseTitle.From(courseTitle),
                [.. learners.Select(LearnerName.From)],
                DueDate.From(dueDate),
                request.RecurrenceMonths is { } months ? RecurrenceInterval.From(months) : null);
            return true;
        }
    }
}
