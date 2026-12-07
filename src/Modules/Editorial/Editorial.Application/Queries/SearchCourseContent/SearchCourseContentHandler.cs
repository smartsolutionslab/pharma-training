using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

/// <summary>
/// Refuses a blank or too long question and a count outside 1 to <see cref="SearchCourseContent.MaximumCount"/> before
/// the index is asked, then answers the index's hits in its order, nearest first.
/// </summary>
public sealed class SearchCourseContentHandler(ICourseContentIndex index)
    : IQueryHandler<SearchCourseContent, Result<EditorialCourseContentSearchDto, ApiError>>
{
    public async Task<Result<EditorialCourseContentSearchDto, ApiError>> HandleAsync(
        SearchCourseContent query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (string.IsNullOrWhiteSpace(query.Question) || query.Question.Length > SearchCourseContent.MaximumQuestionLength)
        {
            return Failure(CourseContentFailures.InvalidSearchQuestion());
        }

        if (query.Count < 1 || query.Count > SearchCourseContent.MaximumCount)
        {
            return Failure(CourseContentFailures.InvalidSearchCount());
        }

        var hits = await index.SearchPublishedAsync(query.Question, query.Count, cancellationToken);
        return Success(hits.ToEditorialCourseContentSearchDto());
    }
}
