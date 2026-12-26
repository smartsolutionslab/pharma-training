using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class AssignmentAnswerMappings
{
    extension(AssignmentAnswer assignment)
    {
        public AssistantOpenCourseDto ToAssistantOpenCourseDto(AssistantAssignmentState state) => new(
            assignment.CourseId,
            assignment.CourseTitle,
            state,
            assignment.DueDate);
    }
}
