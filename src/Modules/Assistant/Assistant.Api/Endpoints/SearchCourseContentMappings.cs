using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

internal static class SearchCourseContentMappings
{
    extension(string question)
    {
        public SearchCourseContent ToSearchCourseContent() => new(SearchQuestion.From(question));
    }
}
