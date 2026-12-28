using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>
/// The assign request as the command that assigns the course. What the caller should expect to be told about (a missing
/// course, learners or due date, a person id that is none, a recurrence no interval has) the endpoint refuses first,
/// each with its own code; what is left is thrown by its factory's guard, which the host answers with 400
/// <c>invalid-argument</c>: the empty Guid as the course among it.
/// </summary>
public static class AssignComplianceCourseRequestMappings
{
    extension(AssignComplianceCourseRequest request)
    {
        /// <summary>The persons to assign, as Compliance's own; none when the body names none or one is not a person.</summary>
        public bool TryToLearners([NotNullWhen(true)] out IReadOnlyList<PersonIdentifier>? learners)
        {
            Ensure.That(request).IsNotNull();

            learners = null;
            if (request.PersonIds is null) return false;

            List<PersonIdentifier> found = [];
            foreach (var each in request.PersonIds)
            {
                if (!PersonIdentifier.TryFrom(each, out var person)) return false;

                found.Add(person);
            }

            learners = found;
            return true;
        }

        public AssignCourse ToAssignCourse(
            PharmacyIdentifier pharmacy,
            IReadOnlyList<PersonIdentifier> learners,
            RecurrenceInterval? recurrence,
            ComplianceCaller caller)
        {
            Ensure.That(request).IsNotNull();

            var course = request.CourseId
                ?? throw new InvalidOperationException("The endpoint refuses a body without a course first.");
            var dueDate = request.DueDate
                ?? throw new InvalidOperationException("The endpoint refuses a body without a due date first.");
            return new AssignCourse(
                pharmacy,
                CourseIdentifier.From(course),
                learners,
                DueDate.From(dueDate),
                recurrence,
                caller.ToPersonIdentifier());
        }
    }
}
