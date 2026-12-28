using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Edge;

/// <summary>
/// #616 T21 (D20): what <c>assign_course</c> asks Compliance through the edge as the caller. The member list is
/// <c>GET /compliance/pharmacies/{id}/members?page=…&amp;pageSize=…</c>, read into person ids and names; the assignment
/// is <c>POST /compliance/pharmacies/{id}/assignments</c> with <c>AssignComplianceCourseRequest</c>'s JSON
/// (<c>courseId</c>, <c>personIds</c>, <c>dueDate</c>, <c>recurrenceMonths</c>), read back into the person ids assigned
/// and those refused with Compliance's code. The POST gets one attempt: a 500 is sent once, through the host's real
/// resilience pipeline, and fails as <c>assistant.module-unavailable</c>.
/// </summary>
public sealed class CourseAssignmentEdgeTests : IDisposable
{
    private const string CallerToken = "the-callers-access-token";

    private static readonly DueDate Due = DueDate.From(new DateOnly(2027, 1, 31));

    private static readonly RecurrenceInterval Yearly = RecurrenceInterval.From(12);

    /// <summary>
    /// Held for a whole test that builds the host's pipeline: the first pipeline built in a process sets up the
    /// resilience options' RangeAttributes, and that setup is not thread-safe.
    /// </summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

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
    public async Task Listing_the_members_asks_compliance_for_a_page_of_the_pharmacys_members_with_the_callers_bearer()
    {
        var pharmacy = Guid.CreateVersion7();
        var anna = Guid.CreateVersion7();
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[{"personId":"{{anna:D}}","name":"Anna Schmidt","jobFunction":"Pharmacist","somethingNew":1}],
             "totalCount":101,"page":2,"pageSize":100}
            """);

        var result = await Modules<IPharmacyMembers>(Signed()).ListMembersAsync(
            PharmacyIdentifier.From(pharmacy),
            PageOf(2),
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.GetLeftPart(UriPartial.Path).ShouldBe($"http://host/compliance/pharmacies/{pharmacy:D}/members");
        var query = QueryHelpers.ParseQuery(request.Uri.Query);
        query["page"].ToString().ShouldBe("2");
        query["pageSize"].ToString().ShouldBe("100");
        request.Authorization.ShouldBe("Bearer " + CallerToken, "Compliance decides whether the caller may assign");
        IReadOnlyList<PharmacyMember> expected = [new PharmacyMember(
            PersonIdentifier.From(anna),
            LearnerName.From("Anna Schmidt"))];
        value.Items.ShouldBe(expected);
        value.TotalCount.ShouldBe(101);
        value.Page.ShouldBe(2);
        value.PageSize.ShouldBe(100);
    }

    [Fact]
    public async Task A_member_whose_name_was_erased_is_listed_without_a_name()
    {
        var erased = Guid.CreateVersion7();
        var anna = Guid.CreateVersion7();
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[{"personId":"{{erased:D}}","name":null,"jobFunction":"Pta"},
                      {"personId":"{{anna:D}}","name":"Anna Schmidt","jobFunction":"Pharmacist"}],
             "totalCount":2,"page":1,"pageSize":100}
            """);

        var result = await Modules<IPharmacyMembers>(Signed()).ListMembersAsync(
            NewPharmacy(),
            Page.First,
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed("one erased person must not hide the rest of the team");
        value.Items.Select(member => member.PersonId.Value).ShouldBe([erased, anna]);
        value.Items[0].Name.ShouldBeNull();
        value.Items[1].Name.ShouldBe(LearnerName.From("Anna Schmidt"));
    }

    /// <summary>A name may be null, never left out: without the key the contract broke.</summary>
    [Fact]
    public async Task A_member_row_without_the_name_key_fails_as_the_module_unavailable()
    {
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[{"personId":"{{Guid.CreateVersion7():D}}","jobFunction":"Pta"}],"totalCount":1,"page":1,"pageSize":100}
            """);

        var result = await Modules<IPharmacyMembers>(Signed()).ListMembersAsync(
            NewPharmacy(),
            Page.First,
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    /// <summary>An empty id is nobody's: the contract broke, and the caller sent nothing wrong.</summary>
    [Fact]
    public async Task A_member_row_with_an_empty_id_fails_as_the_module_unavailable()
    {
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[{"personId":"{{Guid.Empty:D}}","name":"Anna Schmidt"}],"totalCount":1,"page":1,"pageSize":100}
            """);

        var result = await Modules<IPharmacyMembers>(Signed()).ListMembersAsync(
            NewPharmacy(),
            Page.First,
            SizeOf(100),
            TestContext.Current.CancellationToken);

        result.ShouldBeRefused().Code.ShouldBe("assistant.module-unavailable");
    }

    [Theory]
    [InlineData("""{"assigned":[{"personId":"00000000-0000-0000-0000-000000000000"}],"refused":[]}""")]
    [InlineData("""{"assigned":[],"refused":[{"personId":"00000000-0000-0000-0000-000000000000","code":"compliance.x"}]}""")]
    public async Task An_outcome_that_names_an_empty_id_fails_as_the_module_unavailable(string answer)
    {
        edge.Answer(HttpStatusCode.OK, answer);

        var result = await Modules<ICourseAssignments>(Signed()).AssignAsync(
            NewPharmacy(),
            NewCourse(),
            [NewPerson()],
            Due,
            null,
            TestContext.Current.CancellationToken);

        result.ShouldBeRefused().Code.ShouldBe("assistant.module-unavailable");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "assistant.module-refused")]
    [InlineData(HttpStatusCode.NotFound, "assistant.module-not-found")]
    public async Task A_refusal_of_the_member_list_maps_to_a_fixed_assistant_code(
        HttpStatusCode answered,
        string code)
    {
        edge.Answer(answered, """{"code":"compliance.something","detail":"Compliance's own message."}""");

        var result = await Modules<IPharmacyMembers>(Signed()).ListMembersAsync(
            NewPharmacy(),
            Page.First,
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe(code);
    }

    [Fact]
    public async Task Assigning_posts_compliances_request_to_the_pharmacys_assignments_with_the_callers_bearer()
    {
        var pharmacy = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        var anna = Guid.CreateVersion7();
        var ben = Guid.CreateVersion7();
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"assigned":[{"personId":"{{anna:D}}","assignmentId":"{{Guid.CreateVersion7():D}}"}],
             "refused":[{"personId":"{{ben:D}}","code":"compliance.learner-already-assigned","message":"Already assigned."}]}
            """);

        var result = await Modules<ICourseAssignments>(Signed()).AssignAsync(
            PharmacyIdentifier.From(pharmacy),
            CourseIdentifier.From(course),
            [PersonIdentifier.From(anna), PersonIdentifier.From(ben)],
            Due,
            Yearly,
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri.ShouldBe(new Uri($"http://host/compliance/pharmacies/{pharmacy:D}/assignments"));
        request.Authorization.ShouldBe("Bearer " + CallerToken, "Compliance checks the caller's capability again");
        using var body = JsonDocument.Parse(request.Body.ShouldNotBeNull());
        var root = body.RootElement;
        root.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["courseId", "personIds", "dueDate", "recurrenceMonths"],
            ignoreOrder: true);
        root.GetProperty("courseId").GetGuid().ShouldBe(course);
        root.GetProperty("personIds").EnumerateArray().Select(id => id.GetGuid()).ShouldBe([anna, ben]);
        root.GetProperty("dueDate").GetString().ShouldBe("2027-01-31");
        root.GetProperty("recurrenceMonths").GetInt32().ShouldBe(12);
        value.Assigned.ShouldBe([PersonIdentifier.From(anna)]);
        IReadOnlyList<RefusedPerson> expected = [new RefusedPerson(
            PersonIdentifier.From(ben),
            RefusalCode.From("compliance.learner-already-assigned"))];
        value.Refused.ShouldBe(expected);
    }

    [Fact]
    public async Task Assigning_without_recurrence_sends_it_as_null()
    {
        edge.Answer(HttpStatusCode.OK, """{"assigned":[],"refused":[]}""");

        var result = await Modules<ICourseAssignments>(Signed()).AssignAsync(
            NewPharmacy(),
            NewCourse(),
            [NewPerson()],
            Due,
            null,
            TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        using var body = JsonDocument.Parse(edge.Requests.ShouldHaveSingleItem().Body.ShouldNotBeNull());
        body.RootElement.GetProperty("recurrenceMonths").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "assistant.module-refused")]
    [InlineData(HttpStatusCode.Conflict, "assistant.module-rejected")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "assistant.module-rejected")]
    public async Task A_refusal_of_the_assignment_maps_to_a_fixed_assistant_code(
        HttpStatusCode answered,
        string code)
    {
        edge.Answer(answered, """{"code":"compliance.something","detail":"Compliance's own message."}""");

        var result = await Modules<ICourseAssignments>(Signed()).AssignAsync(
            NewPharmacy(),
            NewCourse(),
            [NewPerson()],
            Due,
            Yearly,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe(code);
    }

    [Fact]
    public async Task Without_a_request_assigning_sends_nothing_and_fails_as_no_caller()
    {
        var result = await Modules<ICourseAssignments>(new FixedHttpContextAccessor(null)).AssignAsync(
            NewPharmacy(),
            NewCourse(),
            [NewPerson()],
            Due,
            Yearly,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        edge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_request_listing_the_members_sends_nothing_and_fails_as_no_caller()
    {
        var result = await Modules<IPharmacyMembers>(new FixedHttpContextAccessor(null)).ListMembersAsync(
            NewPharmacy(),
            Page.First,
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        edge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_500_of_the_assignment_is_sent_once_and_fails_as_the_module_unavailable()
    {
        edge.Answer(HttpStatusCode.InternalServerError, """{"code":"compliance.down"}""");

        await OneAtATime.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            await using var provider = Host();
            var result = await provider.GetRequiredService<ICourseAssignments>().AssignAsync(
                NewPharmacy(),
                NewCourse(),
                [NewPerson()],
                Due,
                Yearly,
                TestContext.Current.CancellationToken);

            var error = result.ShouldBeRefused();
            error.Code.ShouldBe("assistant.module-unavailable");
            edge.Requests.Count.ShouldBe(1, "a POST gets one attempt; nothing opts it into retrying");
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    [Fact]
    public void The_module_registers_the_pharmacy_members_and_the_course_assignments()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();

        new AssistantModule().AddServices(services, configuration);

        services.ShouldContain(service => service.ServiceType == typeof(IPharmacyMembers));
        services.ShouldContain(service => service.ServiceType == typeof(ICourseAssignments));
    }

    private static FixedHttpContextAccessor Signed()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + CallerToken;
        return new FixedHttpContextAccessor(context);
    }

    private static PharmacyIdentifier NewPharmacy() => PharmacyIdentifier.From(Guid.CreateVersion7());

    private static CourseIdentifier NewCourse() => CourseIdentifier.From(Guid.CreateVersion7());

    private static PersonIdentifier NewPerson() => PersonIdentifier.From(Guid.CreateVersion7());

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

    private TModules Modules<TModules>(IHttpContextAccessor accessor)
        where TModules : notnull
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton(accessor);
        services.AddEdgeModules();
        services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => edge));
        var provider = services.BuildServiceProvider();
        providers.Add(provider);
        return provider.GetRequiredService<TModules>();
    }

    /// <summary>
    /// The edge modules on a host built with <c>AddServiceDefaults()</c>, so the client has the one standard resilience
    /// handler every client has, without backoff; only the primary handler is the stub edge.
    /// </summary>
    private ServiceProvider Host()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(settings: null);
        builder.AddServiceDefaults();
        builder.Services.AddSingleton<IHttpContextAccessor>(Signed());
        builder.Services.AddEdgeModules();
        builder.Services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => edge));
        builder.Services.PostConfigureAll<HttpStandardResilienceOptions>(options =>
        {
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });
        return builder.Services.BuildServiceProvider();
    }

    /// <summary>Stands in for the edge: answers every request with the one scripted answer and records what was asked.</summary>
    private sealed class StubEdge : HttpMessageHandler
    {
        private (HttpStatusCode Status, string Body) answer = (HttpStatusCode.InternalServerError, "no answer scripted");

        public List<SentRequest> Requests { get; } = [];

        public void Answer(
            HttpStatusCode status,
            string body) => answer = (status, body);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                var sentRequest = new SentRequest(
                    request.Method,
                    request.RequestUri!,
                    request.Headers.Authorization?.ToString(),
                    body);
                Requests.Add(sentRequest);
            }

            var contentType = answer.Status is HttpStatusCode.OK ? "application/json" : "application/problem+json";
            return new HttpResponseMessage(answer.Status)
            {
                RequestMessage = request,
                Content = new StringContent(answer.Body, Encoding.UTF8, contentType),
            };
        }
    }

    private sealed record SentRequest(
        HttpMethod Method,
        Uri Uri,
        string? Authorization,
        string? Body);

    private sealed class FixedHttpContextAccessor(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }
}
