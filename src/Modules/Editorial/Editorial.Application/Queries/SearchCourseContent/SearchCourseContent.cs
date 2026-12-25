using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;

/// <summary>
/// A search of published course content (#616 D8): the <see cref="Count"/> passages of the text chapters of published
/// course versions nearest to the question, nearest first, never a PDF's extracted text (#677). A question is at most
/// <see cref="MaximumQuestionLength"/> characters, and a search asks for 1 to <see cref="MaximumCount"/> passages.
/// </summary>
public sealed record SearchCourseContent(
    string? Question,
    int Count) : IQuery<Result<EditorialCourseContentSearchDto, ApiError>>
{
    public const int MaximumQuestionLength = 1000;

    public const int MaximumCount = 8;
}
