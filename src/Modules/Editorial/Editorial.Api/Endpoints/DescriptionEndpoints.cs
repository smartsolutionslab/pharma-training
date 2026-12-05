using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetCourseDescription;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor sets or replaces a draft's description (#503, docs/adr/0051). Nothing is recorded for four eyes, so the
/// caller's person id is not read. The empty Guid is no version; a description that is no <see cref="CourseDescription"/>
/// is refused with the module's code before it becomes one.
/// </summary>
public sealed class DescriptionEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPut(
            "/course-versions/{id:guid}/description",
            async (Guid id, EditorialDescriptionRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (id == Guid.Empty)
                {
                    return Result<Unit, ApiError>.Failure(CourseVersionFailures.NotFound(id)).ToNoContentHttpResult();
                }

                if (!CourseDescription.TryFrom(request?.Description, out var description))
                {
                    return Result<Unit, ApiError>.Failure(CourseVersionFailures.InvalidDescription()).ToNoContentHttpResult();
                }

                return (await dispatcher.SendAsync(
                    new SetCourseDescription(CourseVersionId.From(id), description),
                    cancellationToken)).ToNoContentHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);
    }
}
