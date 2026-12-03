using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor uploads, sets and removes a draft's thumbnail (#503, docs/adr/0051): asks where the browser uploads the image
/// (200 with a short-lived URL, since nothing is created), names the uploaded blob as the thumbnail (204), or takes the
/// thumbnail away (204, also when there is none). The empty Guid is no version.
/// </summary>
public sealed class ThumbnailEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        // The body is read rather than bound, as the chapter uploads' is, so that a type the converter cannot read (Gif,
        // Svg) is refused with the module's code like a missing or undefined one, instead of the framework's bare 400.
        endpoints.MapPost(
            "/course-versions/{id:guid}/thumbnail-uploads",
            async (Guid id, HttpRequest http, IOptions<JsonOptions> json, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var request = await StrictJsonBody.ReadAsync<EditorialThumbnailUploadRequest>(
                    http,
                    json.Value.SerializerOptions,
                    cancellationToken);
                if (request is not { Type: var type } || !Enum.IsDefined(type))
                {
                    return Result<EditorialThumbnailUploadDto, ApiError>.Failure(CourseVersionFailures.InvalidThumbnailType()).ToHttpResult();
                }

                return (await dispatcher.QueryAsync(
                    new RequestThumbnailUpload(id, type.ToThumbnailType()),
                    cancellationToken)).ToHttpResult();
            })
        .Accepts<EditorialThumbnailUploadRequest>("application/json")
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(StrictJsonBody.Limit))
        .RequireAuthorization(EditorialPolicyNames.Edit);

        // Whether the name was issued for this version's thumbnails, and what was uploaded under it, is the command's to check.
        endpoints.MapPut(
            "/course-versions/{id:guid}/thumbnail",
            async (Guid id, EditorialThumbnailRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (id == Guid.Empty)
                {
                    return Result<Unit, ApiError>.Failure(CourseVersionFailures.NotFound(id)).ToNoContentHttpResult();
                }

                if (!BlobReference.TryFrom(request?.File, out var file))
                {
                    return Result<Unit, ApiError>.Failure(CourseVersionFailures.InvalidThumbnailFile()).ToNoContentHttpResult();
                }

                return (await dispatcher.SendAsync(
                    new SetThumbnail(CourseVersionId.From(id), file),
                    cancellationToken)).ToNoContentHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapDelete(
            "/course-versions/{id:guid}/thumbnail",
            async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (id == Guid.Empty)
                {
                    return Result<Unit, ApiError>.Failure(CourseVersionFailures.NotFound(id)).ToNoContentHttpResult();
                }

                return (await dispatcher.SendAsync(
                    new RemoveThumbnail(CourseVersionId.From(id)),
                    cancellationToken)).ToNoContentHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);
    }
}
