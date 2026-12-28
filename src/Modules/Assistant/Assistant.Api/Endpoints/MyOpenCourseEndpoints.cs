using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// The caller's own open courses in a pharmacy, a page at a time (#616 D11): the endpoint that sends the assistant's
/// tool <c>list_my_open_courses</c>, so the tool requires of its caller what this endpoint requires, a signed-in user.
/// Whether the caller is a member of the pharmacy is Compliance's to decide, on the call made as the caller.
/// </summary>
public sealed class MyOpenCourseEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/my-open-courses",
            async (
                PharmacyIdentifier pharmacyId,
                Page? page,
                PageSize? pageSize,
                IDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                (await dispatcher.QueryAsync(
                    new ListMyOpenCourses(pharmacyId, page ?? Page.First, pageSize ?? PageSize.Default),
                    cancellationToken)).ToHttpResult())
            .RequireAuthorization()
            .Sends<ListMyOpenCourses>();
    }
}
