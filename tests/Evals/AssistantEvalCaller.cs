using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The HTTP request the assistant's tools run in during an eval: a signed-in user, and the endpoint that sends
/// <see cref="SearchCourseContent"/> as the module maps it, <c>GET /assistant/course-content</c>, which requires a
/// signed-in user alone. An agent's tool is sent only for a caller whose access it can check, so without it every
/// search is refused.
/// Every tool call until it is disposed sees it.
/// </summary>
public sealed class AssistantEvalCaller : IDisposable
{
    private readonly ServiceProvider services;

    public AssistantEvalCaller()
    {
        var endpoint = new RouteEndpointBuilder(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/assistant/course-content"),
            0)
        {
            DisplayName = "GET /assistant/course-content",
        };
        endpoint.Metadata.Add(new SendsRequest(typeof(SearchCourseContent)));
        endpoint.Metadata.Add(new AuthorizeAttribute());
        services = new ServiceCollection()
            .AddLogging()
            .AddAuthorizationCore()
            .AddSingleton<EndpointDataSource>(new DefaultEndpointDataSource(endpoint.Build()))
            .BuildServiceProvider();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "evals")], "Evals"));
        new HttpContextAccessor().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };
    }

    public void Dispose()
    {
        new HttpContextAccessor().HttpContext = null;
        services.Dispose();
    }
}
