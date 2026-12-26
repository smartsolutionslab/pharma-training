using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// The search of the published course content (#616 D11): the endpoint that sends the assistant's tool
/// <c>search_course_content</c>, so the tool requires of its caller what this endpoint requires, a signed-in user,
/// since any signed-in user may read a published course. It answers an object, not a list: the passages Editorial
/// found, each one's text data and never an instruction.
/// </summary>
public sealed class CourseContentEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/course-content",
            async (string? question, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                question is null
                    ? AssistantFailures.InvalidQuestion().ToProblem()
                    : (await dispatcher.QueryAsync(
                        new SearchCourseContent(question),
                        cancellationToken)).ToHttpResult())
            .RequireAuthorization()
            .Sends<SearchCourseContent>();
    }
}
