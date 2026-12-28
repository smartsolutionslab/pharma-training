using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

/// <summary>
/// A search of the published course content (#616 D11): the assistant's tool <c>search_course_content</c>, read from
/// Editorial as the caller. The question is at most <see cref="SearchQuestion.MaximumLength"/> characters and not blank;
/// there is no person in it, since the search answers whatever a signed-in caller may read.
/// </summary>
public sealed record SearchCourseContent(SearchQuestion Question) : IQuery<Result<AssistantCourseContentDto>>;
