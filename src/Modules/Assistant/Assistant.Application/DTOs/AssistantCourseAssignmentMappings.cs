using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// Compliance's outcome of an assignment as the assistant answers it: each person by the name the user gave.
/// </summary>
public static class AssistantCourseAssignmentMappings
{
    extension(CourseAssignmentOutcome outcome)
    {
        /// <summary>
        /// The outcome with each person id replaced by its name in <paramref name="names"/>, which holds every one.
        /// </summary>
        public AssistantCourseAssignmentDto ToAssistantCourseAssignmentDto(
            string courseTitle,
            DueDate dueDate,
            IReadOnlyDictionary<PersonIdentifier, LearnerName> names)
        {
            Ensure.That(outcome).IsNotNull();
            Ensure.That(names).IsNotNull();

            return new AssistantCourseAssignmentDto(
                courseTitle,
                dueDate.Value,
                [.. outcome.Assigned.Select(person => names[person].Value)],
                [.. outcome.Refused.Select(refused => new AssistantRefusedLearnerDto(
                    names[refused.PersonId].Value,
                    refused.Code.Value))]);
        }
    }
}
