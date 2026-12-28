using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Edge;

/// <summary>
/// #616 T20 (D19): the assistant's course lookup, <c>list_courses</c>, reads Catalog's page of courses through the edge
/// (<c>GET /catalog/courses?page=…&amp;pageSize=…</c>) as the caller, forwarding the bearer token of the HTTP request the
/// agent runs in, and keeps only each course's id and title: neither the description nor the thumbnail's signed URL
/// reaches the model. The client is the one <c>AddEdgeModules</c> registers, with only the primary handler swapped for a
/// stub edge.
/// </summary>
public sealed class CourseCatalogEdgeTests : IDisposable
{
    private const string CallerToken = "the-callers-access-token";

    private readonly StubEdge edge = new();

    private readonly List<ServiceProvider> providers = [];

    public void Dispose()
    {
        foreach (var provider in providers)
        {
            provider.Dispose();
        }

        edge.Dispose();
    }

    [Fact]
    public async Task Listing_the_courses_asks_the_catalog_for_a_page_with_the_callers_bearer()
    {
        edge.Answer(HttpStatusCode.OK, """{"items":[],"totalCount":0,"page":3,"pageSize":50}""");

        var result = await Catalog(Signed("Bearer " + CallerToken)).ListCoursesAsync(
            PageOf(3),
            SizeOf(50),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.GetLeftPart(UriPartial.Path).ShouldBe("http://host/catalog/courses");
        var query = QueryHelpers.ParseQuery(request.Uri.Query);
        query["page"].ToString().ShouldBe("3");
        query["pageSize"].ToString().ShouldBe("50");
        request.Authorization.ShouldBe(
            "Bearer " + CallerToken,
            "the caller's own token, so Catalog decides as for the web app");
    }

    [Fact]
    public async Task The_courses_keep_their_id_and_title_and_never_the_description_or_the_thumbnail_url()
    {
        var insulin = Guid.CreateVersion7();
        var hygiene = Guid.CreateVersion7();
        const string Thumbnail = "https://storage.example/thumbnails/course.png?sig=signed-secret";
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[
              {"courseId":"{{insulin:D}}","courseVersionId":"{{Guid.CreateVersion7():D}}","versionNumber":2,
               "title":"Insulin richtig lagern","validityMonths":12,"description":"Alles über die Kühlkette.",
               "thumbnailUrl":"{{Thumbnail}}","somethingNew":1},
              {"courseId":"{{hygiene:D}}","courseVersionId":"{{Guid.CreateVersion7():D}}","versionNumber":1,
               "title":"Hygiene","validityMonths":24,"description":null,"thumbnailUrl":null}
            ],"totalCount":12,"page":2,"pageSize":2}
            """);

        var result = await Catalog(Signed("Bearer " + CallerToken)).ListCoursesAsync(
            PageOf(2),
            SizeOf(2),
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.TotalCount.ShouldBe(12);
        value.Page.ShouldBe(2);
        value.PageSize.ShouldBe(2);
        IReadOnlyList<AssistantCourseDto> expected =
        [
            new AssistantCourseDto(insulin, "Insulin richtig lagern"),
            new AssistantCourseDto(hygiene, "Hygiene"),
        ];
        value.Items.ShouldBe(expected);
        var json = JsonSerializer.Serialize(value);
        json.ShouldNotContain("signed-secret", Case.Sensitive, "a signed URL never reaches the model");
        json.ShouldNotContain("Kühlkette", Case.Sensitive, "the description is not the lookup's");
    }

    [Fact]
    public async Task Without_a_request_listing_the_courses_sends_nothing_and_fails_as_no_caller()
    {
        var result = await Catalog(new FixedHttpContextAccessor(null)).ListCoursesAsync(
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        edge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refusal_of_the_catalog_maps_to_the_module_refused()
    {
        edge.Answer(HttpStatusCode.Forbidden, """{"code":"catalog.something","detail":"Catalog's own message."}""");

        var result = await Catalog(Signed("Bearer " + CallerToken)).ListCoursesAsync(
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-refused");
    }

    [Fact]
    public async Task A_null_course_of_the_catalog_fails_as_the_module_unavailable()
    {
        edge.Answer(HttpStatusCode.OK, """{"items":[null],"totalCount":1,"page":1,"pageSize":20}""");

        var result = await Catalog(Signed("Bearer " + CallerToken)).ListCoursesAsync(
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused("the contract broke; a course is never null");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task A_course_with_an_empty_id_fails_as_the_module_unavailable()
    {
        edge.Answer(
            HttpStatusCode.OK,
            $$"""{"items":[{"courseId":"{{Guid.Empty:D}}","title":"Hygiene"}],"totalCount":1,"page":1,"pageSize":20}""");

        var result = await Catalog(Signed("Bearer " + CallerToken)).ListCoursesAsync(
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        result.ShouldBeRefused().Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public void The_module_registers_the_course_catalog()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();

        new AssistantModule().AddServices(services, configuration);

        services.ShouldContain(service => service.ServiceType == typeof(ICourseCatalog));
    }

    private static FixedHttpContextAccessor Signed(string authorization)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = authorization;
        return new FixedHttpContextAccessor(context);
    }

    private static Page PageOf(int value)
    {
        Page.TryFrom(value, out var page).ShouldBeTrue();
        return page!;
    }

    private static PageSize SizeOf(int value)
    {
        PageSize.TryFrom(value, out var size).ShouldBeTrue();
        return size!;
    }

    private ICourseCatalog Catalog(IHttpContextAccessor accessor)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton(accessor);
        services.AddEdgeModules();
        services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => edge));
        var provider = services.BuildServiceProvider();
        providers.Add(provider);
        return provider.GetRequiredService<ICourseCatalog>();
    }

    /// <summary>Stands in for the edge: answers every request with the one scripted answer and records what was asked.</summary>
    private sealed class StubEdge : HttpMessageHandler
    {
        private (HttpStatusCode Status, string Body) answer = (HttpStatusCode.InternalServerError, "no answer scripted");

        public List<SentRequest> Requests { get; } = [];

        public void Answer(
            HttpStatusCode status,
            string body) => answer = (status, body);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var sentRequest = new SentRequest(
                request.Method,
                request.RequestUri!,
                request.Headers.Authorization?.ToString());
            Requests.Add(sentRequest);
            var contentType = answer.Status is HttpStatusCode.OK ? "application/json" : "application/problem+json";
            var httpResponseMessage = new HttpResponseMessage(answer.Status)
            {
                Content = new StringContent(answer.Body, Encoding.UTF8, contentType),
            };
            return Task.FromResult(httpResponseMessage);
        }
    }

    private sealed record SentRequest(
        HttpMethod Method,
        Uri Uri,
        string? Authorization);

    private sealed class FixedHttpContextAccessor(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }
}
