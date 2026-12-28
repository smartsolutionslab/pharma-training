using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The search's query string as its values, made by their factories, and those values as the search; what a refused one
/// answers is the endpoint's to say.
/// </summary>
internal static class CourseContentSearchMappings
{
    extension(string? question)
    {
        public bool TryToSearchQuestion([NotNullWhen(true)] out SearchQuestion? searchQuestion) =>
            SearchQuestion.TryFrom(question, out searchQuestion);
    }

    extension(int count)
    {
        public bool TryToSearchCount([NotNullWhen(true)] out SearchCount? searchCount) =>
            SearchCount.TryFrom(count, out searchCount);
    }

    extension(SearchQuestion question)
    {
        public SearchCourseContent ToSearchCourseContent(SearchCount count) => new(question, count);
    }
}
