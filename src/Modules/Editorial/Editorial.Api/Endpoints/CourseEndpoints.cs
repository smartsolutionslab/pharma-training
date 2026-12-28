using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.CreateCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.DraftNextVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>An editor starts a course, or the next version of a published one: a draft, whose id the answer carries.</summary>
public sealed class CourseEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost(
            "/courses",
            async (CreateEditorialCourseRequest request, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // A title the caller got wrong is refused before it becomes a value object, whose factory would throw on it.
                if (!request.TryToCourseTitle(out var title))
                {
                    return CourseVersionFailures.InvalidCourseTitle().ToProblem();
                }

                return (await dispatcher.SendAsync(
                    caller.ToCreateCourse(title),
                    cancellationToken)).ToCreatedHttpResult(version => version.Value, CourseVersionEndpoints.Location);
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPost(
            "/course-versions/{id:guid}/next",
            async (CourseVersionIdentifier id, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.SendAsync(
                    id.ToDraftNextVersion(caller),
                    cancellationToken)).ToCreatedHttpResult(version => version.Value, CourseVersionEndpoints.Location))
            .RequireAuthorization(EditorialPolicyNames.Edit);
    }
}
