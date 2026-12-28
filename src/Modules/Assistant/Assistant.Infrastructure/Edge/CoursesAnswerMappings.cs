using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class CoursesAnswerMappings
{
    extension(CoursesAnswer courses)
    {
        public PagedResult<AssistantCourseDto> ToAssistantCoursePage() => new(
            [.. courses.Items.Select(course => course.ToAssistantCourseDto())],
            courses.TotalCount,
            courses.Page,
            courses.PageSize);
    }
}
