using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// The catalog's courses, a page at a time, each with its id and title (#616 D19): the endpoint that sends the
/// assistant's tool <c>list_courses</c>, so the tool requires of its caller what this endpoint requires, a signed-in
/// user, as Catalog's own list does.
/// </summary>
public sealed class CourseEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/courses",
            async (Page? page, PageSize? pageSize, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.QueryAsync(
                    new ListCourses(page ?? Page.First, pageSize ?? PageSize.Default),
                    cancellationToken)).ToHttpResult())
            .RequireAuthorization()
            .Sends<ListCourses>();
    }
}
