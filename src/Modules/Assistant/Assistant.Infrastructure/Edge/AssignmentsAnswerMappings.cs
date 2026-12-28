using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class AssignmentsAnswerMappings
{
    extension(AssignmentsAnswer assignments)
    {
        /// <summary>Compliance's page, holding its assignments once their states are read.</summary>
        public PagedResult<AssistantOpenCourseDto> ToAssistantOpenCoursePage(IReadOnlyList<AssistantOpenCourseDto> courses) =>
            new(courses, assignments.TotalCount, assignments.Page, assignments.PageSize);
    }
}
