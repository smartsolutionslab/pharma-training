using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

/// <summary>
/// Answers the index's hits in its order, nearest first. The question and the count are values the endpoint has
/// checked: a blank or too long question and a count outside 1 to <see cref="SearchCourseContent.MaximumCount"/> are
/// refused before the query is made.
/// </summary>
public sealed class SearchCourseContentHandler(ICourseContentIndex index)
    : IQueryHandler<SearchCourseContent, Result<EditorialCourseContentSearchDto>>
{
    public async Task<Result<EditorialCourseContentSearchDto>> HandleAsync(
        SearchCourseContent query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var hits = await index.SearchPublishedAsync(query.Question, query.Count, cancellationToken);
        return hits.ToEditorialCourseContentSearchDto();
    }
}
