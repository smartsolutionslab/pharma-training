using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class PassageAnswerMappings
{
    extension(PassageAnswer passage)
    {
        public AssistantCoursePassageDto ToAssistantCoursePassageDto() => new(
            passage.CourseId,
            passage.ChapterId,
            passage.CourseTitle,
            passage.ChapterTitle,
            passage.Text);
    }
}
