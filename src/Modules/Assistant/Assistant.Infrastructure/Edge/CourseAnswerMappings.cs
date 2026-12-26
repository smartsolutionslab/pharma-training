using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class CourseAnswerMappings
{
    extension(CourseAnswer course)
    {
        public AssistantCourseDto ToAssistantCourseDto() => new(course.CourseId, course.Title);
    }
}
