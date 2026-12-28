using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The start route over the real dispatcher and use cases, with the module's streams in memory (#697): what it
/// answers comes from the start itself, so a submit of the learner's that lands between the start and the answer does
/// not turn the created attempt into a 409, and the stream is replayed once, for the command, not once per read. The
/// request delegate is invoked directly, with authorization already passed.
/// </summary>
public class ExaminationStartEndpointTests
{
    private const string StartPattern = "/examinations/{id:guid}/attempts";

    [Fact]
    public async Task A_submit_landing_between_the_start_and_its_read_still_answers_201_with_the_started_attempt()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();

        var (status, answer, location) = await StartAsync(
            fixture,
            afterStart: async () => ((await fixture.SubmitAsync()) is AttemptIdentifier).ShouldBeTrue());

        status.ShouldBe((int)HttpStatusCode.Created, answer);
        fixture.Stream().OfType<AttemptSubmitted>().ShouldHaveSingleItem("the submit never landed between the start and its read");
        var started = fixture.Stream().OfType<AttemptStarted>().ShouldHaveSingleItem();
        using var body = JsonDocument.Parse(answer);
        body.RootElement.GetProperty("id").GetGuid().ShouldBe(started.Attempt.Value);
        body.RootElement.GetProperty("number").GetInt32().ShouldBe(1);
        location.ShouldBe($"/assessment/examinations/by-session/{fixture.Session.Value}");
    }

    [Fact]
    public async Task The_start_replays_the_stream_only_for_the_command()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var before = fixture.Store.Loads;

        var (status, body, _) = await StartAsync(fixture, afterStart: () => Task.CompletedTask);

        status.ShouldBe((int)HttpStatusCode.Created, body);
        (fixture.Store.Loads - before).ShouldBe(1);
    }

    private static async Task<(int Status, string Body, string? Location)> StartAsync(
        AttemptFixture fixture,
        Func<Task> afterStart)
    {
        var builder = WebApplication.CreateSlimBuilder();
        fixture.Register(builder.Services);
        builder.Services.AddModuleHandlers(typeof(AssessmentApplicationModule));
        builder.Services.AddDispatcher();
        builder.Services.AddScoped<IDispatcher>(provider => new InterleavingDispatcher(
            new Dispatcher(provider.GetRequiredService),
            afterStart));
        await using var app = builder.Build();
        new ExaminationEndpoints().Map(app);
        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == StartPattern
                && candidate.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Post) == true);

        await using var scope = app.Services.CreateAsyncScope();
        using var response = new MemoryStream();
        IEnumerable<Claim> claims = [new Claim("sub", fixture.Learner.Value.ToString())];
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Bearer")),
        };
        context.Request.Method = HttpMethods.Post;
        context.Request.RouteValues["id"] = fixture.Examination.Value.ToString();
        context.Response.Body = response;

        await endpoint.RequestDelegate!(context);

        return (
            context.Response.StatusCode,
            Encoding.UTF8.GetString(response.ToArray()),
            context.Response.Headers.Location.ToString());
    }
}
