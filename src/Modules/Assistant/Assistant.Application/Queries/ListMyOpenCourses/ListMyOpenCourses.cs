using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;

/// <summary>
/// A page of the caller's own open courses in a pharmacy (#616 D11): the assistant's tool <c>list_my_open_courses</c>,
/// read from Compliance as the caller. The pharmacy is no person, so the model fills it; the caller is the token's
/// subject on Compliance, which refuses a pharmacy the caller is no member of. In an agent's run that
/// <see cref="AssistantRun"/> records, it must be the pharmacy the run selected (#684); sent from the endpoint, it may
/// be any.
/// </summary>
public sealed record ListMyOpenCourses(
    PharmacyIdentifier Pharmacy,
    Page Page,
    PageSize PageSize) : IQuery<Result<PagedResult<AssistantOpenCourseDto>>>;
