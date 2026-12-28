using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests;

/// <summary>
/// A request that leaves out what its use case needs is refused with the module's own code, and neither the model nor
/// another module is asked. The module's own services and endpoints are used as the host adds them, with the real
/// dispatcher; the request delegate is invoked directly, with authorization already passed.
/// </summary>
public sealed class IncompleteRequestEndpointTests : IAsyncDisposable
{
    private const string Search = "/assistant/course-content";
    private const string Answers = "/assistant/answers";
    private const string Assignments = "/assistant/pharmacies/{pharmacyId:guid}/assignments";

    private readonly FakeChatClient model = new("unused");
    private readonly ICourseContent courseContent = Substitute.For<ICourseContent>();
    private readonly IPharmacyMembers members = Substitute.For<IPharmacyMembers>();
    private readonly WebApplication app;

    public IncompleteRequestEndpointTests()
    {
        var builder = WebApplication.CreateSlimBuilder();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        builder.Services.AddDispatcher();
        builder.Services.AddSingleton<IChatClient>(model);
        builder.Services.AddSingleton(TimeProvider.System);
        new AssistantModule().AddServices(builder.Services, configuration);
        builder.Services
            .AddSingleton(courseContent)
            .AddSingleton(members);
        app = builder.Build();
        new AssistantModule().MapEndpoints(app);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?question=")]
    [InlineData("?question=%20")]
    public async Task A_search_without_a_question_is_refused_without_asking_editorial(string queryString)
    {
        var answer = await SendAsync(HttpMethods.Get, Search, queryString, body: null);

        answer.ShouldBe(RefusedAs(AssistantFailures.InvalidQuestion()));
        answer.Code.ShouldBe("assistant.invalid-question");
        courseContent.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"question":null}""")]
    [InlineData("""{"question":""}""")]
    [InlineData("""{"question":" "}""")]
    public async Task A_question_to_the_assistant_left_out_is_refused_without_asking_the_model(string body)
    {
        var answer = await SendAsync(HttpMethods.Post, Answers, queryString: "", body);

        answer.ShouldBe(RefusedAs(AssistantFailures.InvalidQuestion()));
        answer.Code.ShouldBe("assistant.invalid-question");
        model.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"learners":["Anna Schmidt"],"dueDate":"2027-03-31"}""")]
    [InlineData("""{"courseTitle":"Hygiene","dueDate":"2027-03-31"}""")]
    [InlineData("""{"courseTitle":"Hygiene","learners":["Anna Schmidt"]}""")]
    [InlineData("""{"courseTitle":" ","learners":["Anna Schmidt"],"dueDate":"2027-03-31"}""")]
    [InlineData("""{"courseTitle":"Hygiene","learners":["Anna Schmidt",null],"dueDate":"2027-03-31"}""")]
    public async Task An_assignment_with_a_field_left_out_is_refused_without_asking_compliance(string body)
    {
        var answer = await SendAsync(HttpMethods.Post, Assignments, queryString: "", body);

        answer.ShouldBe(RefusedAs(AssistantFailures.InvalidAssignment()));
        answer.Code.ShouldBe("assistant.invalid-assignment");
        members.ReceivedCalls().ShouldBeEmpty();
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        model.Dispose();
    }

    private static Answer RefusedAs(ApiError error) => new(HttpStatusCode.BadRequest, error.Code, error.Message);

    private async Task<Answer> SendAsync(
        string method,
        string route,
        string queryString,
        string? body)
    {
        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == route);
        await using var scope = app.Services.CreateAsyncScope();
        using var response = new MemoryStream();
        IEnumerable<Claim> claims = [new Claim("sub", Guid.CreateVersion7().ToString())];
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Bearer")),
        };
        context.Request.Method = method;
        context.Request.QueryString = new QueryString(queryString);
        context.Request.RouteValues["pharmacyId"] = Guid.CreateVersion7().ToString();
        if (body is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Request.ContentType = "application/json";
            context.Request.Body = new MemoryStream(bytes);
            context.Request.ContentLength = bytes.Length;
            context.Features.Set<IHttpRequestBodyDetectionFeature>(new WithBody());
        }

        context.Response.Body = response;

        await endpoint.RequestDelegate.ShouldNotBeNull()(context);

        using var problem = JsonDocument.Parse(response.ToArray());
        return new Answer(
            (HttpStatusCode)context.Response.StatusCode,
            problem.RootElement.GetProperty("code").GetString(),
            problem.RootElement.GetProperty("title").GetString());
    }

    private sealed record Answer(
        HttpStatusCode Status,
        string? Code,
        string? Title);

    /// <summary>Tells the request delegate the request has a body, as a server does for a POST that sends one.</summary>
    private sealed class WithBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }
}
