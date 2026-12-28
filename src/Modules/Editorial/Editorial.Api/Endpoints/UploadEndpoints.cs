using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestChapterUpload;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor asks where the browser uploads a draft's PDF or video: 200 with a short-lived URL, since nothing of this
/// API is created; the chapter then names the upload's blob as its file.
/// </summary>
public sealed class UploadEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        // The body is read here rather than bound, so that a kind the converter cannot read (Text, which takes no file)
        // is refused with the module's code like a missing or undefined one, instead of the framework's bare 400. The
        // document describes it as EditorialUploadRequest, whose kind names exactly what is accepted: Pdf or Video.
        endpoints.MapPost(
            "/course-versions/{id:guid}/uploads",
            async (CourseVersionIdentifier id, HttpRequest http, IOptions<JsonOptions> json, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var request = await StrictJsonBody.ReadAsync<EditorialUploadRequest>(
                    http,
                    json.Value.SerializerOptions,
                    cancellationToken);
                if (request is not { Kind: var kind } || !Enum.IsDefined(kind))
                {
                    return CourseVersionFailures.InvalidUploadKind().ToProblem();
                }

                return (await dispatcher.QueryAsync(
                    request.ToRequestChapterUpload(id),
                    cancellationToken)).ToHttpResult();
            })
        .Accepts<EditorialUploadRequest>("application/json")
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(StrictJsonBody.Limit))
        .RequireAuthorization(EditorialPolicyNames.Edit);
    }
}
