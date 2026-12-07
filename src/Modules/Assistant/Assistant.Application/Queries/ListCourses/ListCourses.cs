using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;

/// <summary>
/// A page of the catalog's courses (#616 D19): the assistant's tool <c>list_courses</c>, read from Catalog as the caller,
/// so the model can name a course exactly. Course titles are open to every signed-in user.
/// </summary>
public sealed record ListCourses(
    Page Page,
    PageSize PageSize) : IQuery<Result<PagedResult<AssistantCourseDto>, ApiError>>;
