using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class SearchAnswerMappings
{
    extension(SearchAnswer answer)
    {
        public AssistantCourseContentDto ToAssistantCourseContentDto() =>
            new([.. answer.Passages.Select(passage => passage.ToAssistantCoursePassageDto())]);
    }
}
