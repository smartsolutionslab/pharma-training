using System.Net;
using System.Security.Claims;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// <c>POST /course-versions/{id}/next</c> binds the calling editor and the version before anything is dispatched, and
/// answers a drafted version with 201, its location and its id. A token without a person is refused by the module's
/// group with 403 <c>editorial.identity-incomplete</c> before anything binds; the endpoint's request delegate is invoked
/// directly here, with authorization already passed, so such a caller, like the empty Guid, binds as none, which the host
/// answers with 400.
/// </summary>
public class NextVersionEndpointTests
{
    private const string Route = "/course-versions/{id:guid}/next";

    private static readonly Claim[] EditorClaims =
    [
        new Claim("name", "Erika Editor"),
        new Claim("sub", Guid.CreateVersion7().ToString()),
    ];

    private static readonly ClaimsPrincipal Editor = new(new ClaimsIdentity(EditorClaims, "Bearer"));

    [Fact]
    public async Task A_caller_without_a_person_binds_no_caller_and_nothing_is_dispatched()
    {
        var dispatcher = Dispatching(Guid.CreateVersion7());
        IEnumerable<Claim> claims = [new Claim("name", "Erika Editor")];
        var withoutPerson = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Bearer"));

        var (status, _, body) = await PostAsync(Guid.CreateVersion7(), withoutPerson, dispatcher);

        status.ShouldBe((int)HttpStatusCode.BadRequest, "POST …/next by a caller whose token names no person");
        CodeOf(body).ShouldBeNull();
        await dispatcher.DidNotReceive().SendAsync(
            Arg.Any<ICommand<Result<CourseVersionIdentifier>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_empty_guid_binds_no_version_and_nothing_is_dispatched()
    {
        var dispatcher = Dispatching(Guid.CreateVersion7());

        var (status, _, body) = await PostAsync(Guid.Empty, Editor, dispatcher);

        status.ShouldBe((int)HttpStatusCode.BadRequest);
        CodeOf(body).ShouldBeNull();
        await dispatcher.DidNotReceive().SendAsync(
            Arg.Any<ICommand<Result<CourseVersionIdentifier>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_next_version_answers_201_with_its_location_and_id()
    {
        var newId = Guid.CreateVersion7();
        var dispatcher = Dispatching(newId);

        var (status, location, body) = await PostAsync(Guid.CreateVersion7(), Editor, dispatcher);

        status.ShouldBe((int)HttpStatusCode.Created);
        location.ShouldBe($"/editorial/course-versions/{newId}");
        JsonSerializer.Deserialize<Guid>(body).ShouldBe(newId);
    }

    private static IDispatcher Dispatching(Guid newId)
    {
        var dispatcher = Substitute.For<IDispatcher>();
        dispatcher.SendAsync(Arg.Any<ICommand<Result<CourseVersionIdentifier>>>(), Arg.Any<CancellationToken>())
            .Returns((Result<CourseVersionIdentifier>)CourseVersionIdentifier.From(newId));
        return dispatcher;
    }

    private static async Task<(int Status, string? Location, byte[] Body)> PostAsync(
        Guid id,
        ClaimsPrincipal user,
        IDispatcher dispatcher)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(dispatcher);
        await using var app = builder.Build();
        new CourseEndpoints().Map(app);
        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .SingleOrDefault(candidate => candidate.RoutePattern.RawText == Route);
        endpoint.ShouldNotBeNull($"CourseEndpoints maps no POST {Route}");

        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = app.Services, User = user };
        context.Request.Method = HttpMethods.Post;
        context.Request.RouteValues["id"] = id.ToString();
        context.Response.Body = body;

        await endpoint.RequestDelegate!(context);

        return (context.Response.StatusCode, context.Response.Headers.Location.ToString(), body.ToArray());
    }

    private static string? CodeOf(byte[] body)
    {
        if (body.Length == 0) return null;

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
