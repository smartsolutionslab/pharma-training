using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// A pharmacy team's overdue courses, a page of members at a time (#616 D11): the endpoint that sends the assistant's
/// tool <c>list_team_overdue_courses</c>, so the tool requires of its caller what this endpoint requires, a signed-in
/// user. Whether the caller may view the team is Compliance's to decide, on the call made as the caller. It answers an
/// object with the page of members inside, as Compliance's matrix does, not a list.
/// </summary>
public sealed class TeamOverdueCourseEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/pharmacies/{pharmacyId}/overdue-courses",
            async (
                PharmacyIdentifier pharmacyId,
                Page? page,
                PageSize? pageSize,
                IDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                (await dispatcher.QueryAsync(
                    new ListTeamOverdueCourses(pharmacyId, page ?? Page.First, pageSize ?? PageSize.Default),
                    cancellationToken)).ToHttpResult())
            .RequireAuthorization()
            .Sends<ListTeamOverdueCourses>();
    }
}
