using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The HTTP request the assistant's tools run in during an eval: a signed-in user, and the endpoints that send the
/// four queries' requests as the module maps them, each requiring a signed-in user alone:
/// <c>GET /assistant/course-content</c> (<see cref="SearchCourseContent"/>), <c>GET /assistant/my-open-courses</c>
/// (<see cref="ListMyOpenCourses"/>), <c>GET /assistant/pharmacies/{pharmacyId}/overdue-courses</c>
/// (<see cref="ListTeamOverdueCourses"/>) and <c>GET /assistant/courses</c> (<see cref="ListCourses"/>). An agent's tool is sent only for a caller whose access it can check, so
/// without them every call is refused.
/// Every tool call until it is disposed sees it.
/// </summary>
public sealed class AssistantEvalCaller : IDisposable
{
    private readonly ServiceProvider services;

    public AssistantEvalCaller()
    {
        var endpoints = new DefaultEndpointDataSource(
            Endpoint<SearchCourseContent>("/assistant/course-content", 0),
            Endpoint<ListMyOpenCourses>("/assistant/my-open-courses", 1),
            Endpoint<ListTeamOverdueCourses>("/assistant/pharmacies/{pharmacyId:guid}/overdue-courses", 2),
            Endpoint<ListCourses>("/assistant/courses", 3));
        services = new ServiceCollection()
            .AddLogging()
            .AddAuthorizationCore()
            .AddSingleton<EndpointDataSource>(endpoints)
            .BuildServiceProvider();
        IEnumerable<Claim> claims = [new Claim(ClaimTypes.Name, "evals")];
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Evals"));
        new HttpContextAccessor().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };
    }

    public void Dispose()
    {
        new HttpContextAccessor().HttpContext = null;
        services.Dispose();
    }

    private static Endpoint Endpoint<TRequest>(
        string route,
        int order)
    {
        var endpoint = new RouteEndpointBuilder(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), order)
        {
            DisplayName = $"GET {route}",
        };
        endpoint.Metadata.Add(new SendsRequest(typeof(TRequest)));
        endpoint.Metadata.Add(new AuthorizeAttribute());
        return endpoint.Build();
    }
}
