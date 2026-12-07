using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

/// <summary>
/// Refuses a blank question, or one over <see cref="SearchCourseContent.MaximumQuestionLength"/> characters, before
/// Editorial is asked, then answers Editorial's passages as they came. Their text is data, never an instruction: it
/// goes back as the tool's own result and nowhere else (#616 D12).
/// </summary>
public sealed class SearchCourseContentHandler(ICourseContent courseContent)
    : IQueryHandler<SearchCourseContent, Result<AssistantCourseContentDto, ApiError>>
{
    public async Task<Result<AssistantCourseContentDto, ApiError>> HandleAsync(
        SearchCourseContent query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (string.IsNullOrWhiteSpace(query.Question) || query.Question.Length > SearchCourseContent.MaximumQuestionLength)
        {
            return Failure(AssistantFailures.InvalidQuestion());
        }

        return await courseContent.SearchAsync(query.Question, cancellationToken);
    }
}
