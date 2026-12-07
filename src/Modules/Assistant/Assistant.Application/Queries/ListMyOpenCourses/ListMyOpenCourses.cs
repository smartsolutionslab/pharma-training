using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;

/// <summary>
/// A page of the caller's own open courses in a pharmacy (#616 D11): the assistant's tool <c>list_my_open_courses</c>,
/// read from Compliance as the caller. The pharmacy is no person, so the model fills it; the caller is the token's
/// subject on Compliance, which refuses a pharmacy the caller is no member of.
/// </summary>
public sealed record ListMyOpenCourses(
    Guid Pharmacy,
    Page Page,
    PageSize PageSize) : IQuery<Result<PagedResult<AssistantOpenCourseDto>, ApiError>>;
