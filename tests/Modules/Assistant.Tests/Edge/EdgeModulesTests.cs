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

using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Edge;

/// <summary>
/// #616 T10 (D10, D11): the assistant's tools call the owning module's existing endpoints through the edge
/// (<c>http://host</c>, by service discovery) as the caller, forwarding the bearer token of the HTTP request the agent
/// runs in. Without that request or token nothing is sent and the call fails <c>assistant.no-caller</c>. The owning
/// service's failures map to fixed <c>assistant.module-*</c> codes; its JSON is read into the assistant's own DTOs, which
/// drop what must not reach the model (a thumbnail's signed URL, a member's id). The clients are the ones
/// <c>AddEdgeModules</c> registers, with only the primary handler swapped for a stub edge.
/// </summary>
public sealed class EdgeModulesTests : IDisposable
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
    public async Task A_search_sends_the_question_to_editorial_through_the_edge_with_the_callers_bearer()
    {
        edge.Answer(HttpStatusCode.OK, """{"passages":[]}""");

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.GetLeftPart(UriPartial.Path).ShouldBe("http://host/editorial/course-content/search");
        var query = QueryHelpers.ParseQuery(request.Uri.Query);
        query["question"].ToString().ShouldBe("Wie lagere ich Insulin?");
        query["count"].ToString().ShouldBe("5");
        request.Authorization.ShouldBe(
            "Bearer " + CallerToken,
            "the caller's own token, so Editorial decides as for the web app");
    }

    [Fact]
    public async Task Listing_my_open_courses_asks_compliance_for_my_assignments_with_the_callers_bearer()
    {
        var pharmacy = Guid.CreateVersion7();
        edge.Answer(HttpStatusCode.OK, """{"items":[],"totalCount":0,"page":2,"pageSize":10}""");

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(pharmacy),
            PageOf(2),
            SizeOf(10),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.GetLeftPart(UriPartial.Path).ShouldBe("http://host/compliance/me/assignments");
        var query = QueryHelpers.ParseQuery(request.Uri.Query);
        Guid.Parse(query["pharmacyId"].ToString()).ShouldBe(pharmacy);
        query["page"].ToString().ShouldBe("2");
        query["pageSize"].ToString().ShouldBe("10");
        request.Authorization.ShouldBe("Bearer " + CallerToken);
    }

    [Fact]
    public async Task Listing_the_teams_overdue_courses_asks_compliance_for_the_matrix_with_the_callers_bearer()
    {
        var pharmacy = Guid.CreateVersion7();
        edge.Answer(HttpStatusCode.OK, Matrix([], [], totalCount: 0));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(pharmacy),
            PageOf(3),
            SizeOf(25),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        var request = edge.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.GetLeftPart(UriPartial.Path).ShouldBe($"http://host/compliance/pharmacies/{pharmacy:D}/matrix");
        var query = QueryHelpers.ParseQuery(request.Uri.Query);
        query["page"].ToString().ShouldBe("3");
        query["pageSize"].ToString().ShouldBe("25");
        request.Authorization.ShouldBe("Bearer " + CallerToken);
    }

    [Theory]
    [InlineData("no request")]
    [InlineData("no header")]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer ")]
    public async Task Without_a_callers_bearer_nothing_is_sent_and_the_search_fails_as_no_caller(string authorization)
    {
        var accessor = authorization switch
        {
            "no request" => new FixedHttpContextAccessor(null),
            "no header" => new FixedHttpContextAccessor(new DefaultHttpContext()),
            _ => Signed(authorization),
        };

        var result = await Modules<ICourseContent>(accessor).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        error.Status.ShouldBe(HttpStatusCode.Unauthorized);
        edge.Requests.ShouldBeEmpty("a consumer or a background job has no caller, so nothing goes to the edge");
    }

    [Fact]
    public async Task Without_a_request_listing_my_open_courses_sends_nothing_and_fails_as_no_caller()
    {
        var result = await Modules<IMyAssignments>(new FixedHttpContextAccessor(null)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        edge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_request_listing_the_teams_overdue_courses_sends_nothing_and_fails_as_no_caller()
    {
        var result = await Modules<ITeamCompliance>(new FixedHttpContextAccessor(null)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-caller");
        edge.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "assistant.module-refused", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Forbidden, "assistant.module-refused", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, "assistant.module-not-found", HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest, "assistant.module-rejected", HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Conflict, "assistant.module-rejected", HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "assistant.module-rejected", HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "assistant.module-rejected", HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests, "assistant.module-limit-reached", HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError, "assistant.module-unavailable", HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway, "assistant.module-unavailable", HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "assistant.module-unavailable", HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout, "assistant.module-unavailable", HttpStatusCode.ServiceUnavailable)]
    public async Task A_failure_of_the_owning_service_maps_to_a_fixed_assistant_code(
        HttpStatusCode answered,
        string code,
        HttpStatusCode status)
    {
        edge.Answer(answered, Problem("editorial.something-of-its-own", "Editorial's own message, never passed on."));

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe(code);
        error.Status.ShouldBe(status);
        error.Message.ShouldNotBeNullOrWhiteSpace();
        error.Message.ShouldNotContain(
            "Editorial's own message",
            Case.Insensitive,
            "one message per code (ADR 0027)");
    }

    [Fact]
    public async Task No_connection_to_the_edge_fails_as_the_module_unavailable()
    {
        edge.Fail(new HttpRequestException("Connection refused"));

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
        error.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task A_timeout_of_the_edge_fails_as_the_module_unavailable()
    {
        var taskCanceledException = new TaskCanceledException("The request timed out.", new TimeoutException());
        edge.Fail(taskCanceledException);

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task A_refusal_of_the_matrix_maps_to_the_module_refused()
    {
        edge.Answer(HttpStatusCode.Forbidden, Problem("compliance.capability-missing", "You may not view this team."));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-refused");
    }

    [Fact]
    public async Task A_pharmacy_compliance_does_not_find_for_my_assignments_maps_to_the_module_not_found()
    {
        edge.Answer(HttpStatusCode.NotFound, Problem("compliance.pharmacy-not-found", "No such pharmacy."));

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-not-found");
    }

    [Fact]
    public async Task The_passages_found_are_the_assistants_own_dtos_in_editorials_order()
    {
        var course = Guid.CreateVersion7();
        var chapter = Guid.CreateVersion7();
        var secondCourse = Guid.CreateVersion7();
        var secondChapter = Guid.CreateVersion7();
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"passages":[
              {"courseId":"{{course:D}}","courseVersionId":"{{Guid.CreateVersion7():D}}","chapterId":"{{chapter:D}}",
               "courseTitle":"Insulin","chapterTitle":"Lagerung","text":"Kühl lagern.","somethingNew":1},
              {"courseId":"{{secondCourse:D}}","courseVersionId":"{{Guid.CreateVersion7():D}}","chapterId":"{{secondChapter:D}}",
               "courseTitle":"Hygiene","chapterTitle":"Hände","text":"Hände waschen."}
            ]}
            """);

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        IReadOnlyList<AssistantCoursePassageDto> expected =
        [
            new AssistantCoursePassageDto(course, chapter, "Insulin", "Lagerung", "Kühl lagern."),
            new AssistantCoursePassageDto(secondCourse, secondChapter, "Hygiene", "Hände", "Hände waschen."),
        ];
        value.Passages.ShouldBe(expected);
    }

    [Fact]
    public async Task My_open_courses_keep_course_title_state_and_due_date_and_never_the_thumbnail_url()
    {
        var course = Guid.CreateVersion7();
        const string Thumbnail = "https://storage.example/thumbnails/course.png?sig=signed-secret";
        edge.Answer(
            HttpStatusCode.OK,
            $$"""
            {"items":[
              {"assignmentId":"{{Guid.CreateVersion7():D}}","courseId":"{{course:D}}","courseTitle":"Insulin",
               "state":"Overdue","dueDate":"2026-11-30","startCourseVersionId":null,"continuesSession":false,
               "description":"Alles über Insulin.","thumbnailUrl":"{{Thumbnail}}"}
            ],"totalCount":7,"page":2,"pageSize":1}
            """);

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            PageOf(2),
            SizeOf(1),
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.TotalCount.ShouldBe(7);
        value.Page.ShouldBe(2);
        value.PageSize.ShouldBe(1);
        var expected = new AssistantOpenCourseDto(
            course,
            "Insulin",
            AssistantAssignmentState.Overdue,
            new DateOnly(2026, 11, 30));
        value.Items.ShouldHaveSingleItem().ShouldBe(expected);
        JsonSerializer.Serialize(value).ShouldNotContain(
            "signed-secret",
            Case.Sensitive,
            "a signed URL never reaches the model");
    }

    [Theory]
    [InlineData("Open", AssistantAssignmentState.Open)]
    [InlineData("InProgress", AssistantAssignmentState.InProgress)]
    [InlineData("Locked", AssistantAssignmentState.Locked)]
    [InlineData("Overdue", AssistantAssignmentState.Overdue)]
    public async Task Each_state_of_an_open_course_is_read_by_its_name(
        string answered,
        AssistantAssignmentState expected)
    {
        edge.Answer(HttpStatusCode.OK, Assignments(answered));

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.Items.ShouldHaveSingleItem().State.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Paused")]
    public async Task A_state_the_assistant_does_not_know_fails_as_the_module_unavailable(string answered)
    {
        edge.Answer(HttpStatusCode.OK, Assignments(answered));

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused("the contract broke; the assistant never guesses a state");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task The_team_matrix_keeps_only_the_overdue_cells_with_their_course_titles_and_drops_the_member_ids()
    {
        var insulin = Guid.CreateVersion7();
        var hygiene = Guid.CreateVersion7();
        var anna = Guid.CreateVersion7();
        var ben = Guid.CreateVersion7();
        var courses = new[]
        {
            Column(insulin, "Insulin"),
            Column(hygiene, "Hygiene"),
        };
        var members = new[]
        {
            Row(anna, "Anna", Cell(insulin, "Overdue", "2026-11-30"), Cell(hygiene, "Completed", "2026-10-01")),
            Row(ben, "Ben", Cell(insulin, "Open", "2027-01-15"), Cell(hygiene, "Overdue", "2026-11-15")),
        };
        edge.Answer(HttpStatusCode.OK, Matrix(courses, members, totalCount: 12, page: 2, pageSize: 2));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            PageOf(2),
            SizeOf(2),
            TestContext.Current.CancellationToken);

        var overdue = result.ShouldSucceed();
        overdue.OverdueAssignments.ShouldBe(2);
        overdue.Assignments.ShouldBe(4);
        overdue.Members.TotalCount.ShouldBe(12, "the page is the matrix's, so the total counts its members");
        overdue.Members.Page.ShouldBe(2);
        overdue.Members.PageSize.ShouldBe(2);
        IReadOnlyList<AssistantOverdueCourseDto> expected =
        [
            new AssistantOverdueCourseDto(insulin, "Insulin", new DateOnly(2026, 11, 30)),
        ];
        overdue.Members.Items.Single(member => member.Name == "Anna").Courses.ShouldBe(expected);
        IReadOnlyList<AssistantOverdueCourseDto> expectedAssistantOverdueCourseDtos =
        [
            new AssistantOverdueCourseDto(hygiene, "Hygiene", new DateOnly(2026, 11, 15)),
        ];
        overdue.Members.Items.Single(member => member.Name == "Ben").Courses.ShouldBe(
            expectedAssistantOverdueCourseDtos);
        var json = JsonSerializer.Serialize(overdue);
        json.ShouldNotContain(anna.ToString("D"), Case.Insensitive, "the model needs a name, never an id");
        json.ShouldNotContain(ben.ToString("D"), Case.Insensitive);
    }

    [Fact]
    public async Task A_member_whose_name_was_erased_is_listed_without_a_name()
    {
        var insulin = Guid.CreateVersion7();
        var courses = new[]
        {
            Column(insulin, "Insulin"),
        };
        var members = new[]
        {
            Row(Guid.CreateVersion7(), null, Cell(insulin, "Overdue", "2026-11-30")),
            Row(Guid.CreateVersion7(), "Ben", Cell(insulin, "Overdue", "2026-11-15")),
        };
        edge.Answer(HttpStatusCode.OK, Matrix(courses, members, totalCount: 2));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed("one erased person must not hide the rest of the team");
        value.Members.Items.Count.ShouldBe(2);
        value.Members.Items[0].Name.ShouldBeNull();
        value.Members.Items[1].Name.ShouldBe("Ben");
    }

    /// <summary>A name may be null, never left out: without the key the contract broke.</summary>
    [Fact]
    public async Task A_member_row_without_the_name_key_fails_as_the_module_unavailable()
    {
        var insulin = Guid.CreateVersion7();
        var row = Row(Guid.CreateVersion7(), null, Cell(insulin, "Overdue", "2026-11-30"))
            .Replace("\"name\":null,", string.Empty, StringComparison.Ordinal);
        row.ShouldNotContain("\"name\"");
        edge.Answer(HttpStatusCode.OK, Matrix([Column(insulin, "Insulin")], [row], totalCount: 1));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task A_member_without_an_overdue_course_has_none_listed()
    {
        var insulin = Guid.CreateVersion7();
        var courses = new[]
        {
            Column(insulin, "Insulin"),
        };
        var members = new[] { Row(Guid.CreateVersion7(), "Clara", Cell(insulin, "Completed", "2026-10-01")) };
        edge.Answer(HttpStatusCode.OK, Matrix(courses, members, totalCount: 1));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.Members.TotalCount.ShouldBe(1);
        value.Members.Items.SelectMany(member => member.Courses).ShouldBeEmpty();
    }

    /// <summary>Every state Compliance's matrix names (its <c>ComplianceAssignmentState</c>) is read, overdue or not.</summary>
    [Theory]
    [InlineData("Open")]
    [InlineData("InProgress")]
    [InlineData("Locked")]
    [InlineData("Overdue")]
    [InlineData("Completed")]
    [InlineData("CompletedLate")]
    public async Task Each_state_of_a_matrix_cell_compliance_knows_is_read(string answered)
    {
        var insulin = Guid.CreateVersion7();
        var courses = new[]
        {
            Column(insulin, "Insulin"),
        };
        var members = new[] { Row(Guid.CreateVersion7(), "Clara", Cell(insulin, answered, "2026-10-01")) };
        edge.Answer(HttpStatusCode.OK, Matrix(courses, members, totalCount: 1));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        result.ShouldSucceed($"'{answered}' is one of Compliance's states");
    }

    [Theory]
    [InlineData("Paused")]
    [InlineData("overdue")]
    [InlineData("")]
    public async Task A_matrix_cell_in_a_state_compliance_does_not_name_fails_as_the_module_unavailable(string answered)
    {
        var insulin = Guid.CreateVersion7();
        var courses = new[]
        {
            Column(insulin, "Insulin"),
        };
        var members = new[] { Row(Guid.CreateVersion7(), "Clara", Cell(insulin, answered, "2026-10-01")) };
        edge.Answer(HttpStatusCode.OK, Matrix(courses, members, totalCount: 1));

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused("the contract broke; the assistant never takes an unknown state for not overdue");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task A_null_passage_of_the_search_fails_as_the_module_unavailable()
    {
        edge.Answer(HttpStatusCode.OK, """{"passages":[null]}""");

        var result = await Modules<ICourseContent>(Signed("Bearer " + CallerToken)).SearchAsync(
            SearchQuestion.From("Wie lagere ich Insulin?"),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused("the contract broke; a passage is never null");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public async Task A_null_assignment_of_my_open_courses_fails_as_the_module_unavailable()
    {
        edge.Answer(HttpStatusCode.OK, """{"items":[null],"totalCount":1,"page":1,"pageSize":20}""");

        var result = await Modules<IMyAssignments>(Signed("Bearer " + CallerToken)).ListOpenCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused("the contract broke; an assignment is never null");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Theory]
    [InlineData("a null course column")]
    [InlineData("a null member row")]
    [InlineData("a null cell")]
    public async Task A_null_element_of_the_team_matrix_fails_as_the_module_unavailable(string broken)
    {
        var insulin = Guid.CreateVersion7();
        var column = Column(insulin, "Insulin");
        var row = Row(Guid.CreateVersion7(), "Anna", Cell(insulin, "Overdue", "2026-11-30"));
        var matrix = broken switch
        {
            "a null course column" => Matrix([column, "null"], [row], totalCount: 1),
            "a null member row" => Matrix([column], [row, "null"], totalCount: 2),
            _ => Matrix([column], [Row(Guid.CreateVersion7(), "Ben", "null")], totalCount: 1),
        };
        edge.Answer(HttpStatusCode.OK, matrix);

        var result = await Modules<ITeamCompliance>(Signed("Bearer " + CallerToken)).ListOverdueCoursesAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused($"the contract broke: {broken}");
        error.Code.ShouldBe("assistant.module-unavailable");
    }

    [Fact]
    public void The_module_registers_the_three_edge_modules()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();

        new AssistantModule().AddServices(services, configuration);

        services.ShouldContain(service => service.ServiceType == typeof(ICourseContent));
        services.ShouldContain(service => service.ServiceType == typeof(IMyAssignments));
        services.ShouldContain(service => service.ServiceType == typeof(ITeamCompliance));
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

    private static string Problem(
        string code,
        string detail) =>
        $$"""{"type":"about:blank","title":"Refused","status":400,"detail":"{{detail}}","code":"{{code}}"}""";

    private static string Assignments(string state) =>
        $$"""
        {"items":[
          {"assignmentId":"{{Guid.CreateVersion7():D}}","courseId":"{{Guid.CreateVersion7():D}}","courseTitle":"Insulin",
           "state":"{{state}}","dueDate":"2026-11-30","startCourseVersionId":null,"continuesSession":false,
           "description":null,"thumbnailUrl":null}
        ],"totalCount":1,"page":1,"pageSize":20}
        """;

    private static string Cell(
        Guid course,
        string state,
        string dueDate) =>
        $$"""
        {"courseId":"{{course:D}}","assignmentId":"{{Guid.CreateVersion7():D}}","state":"{{state}}",
         "dueDate":"{{dueDate}}","lastCompletedOn":null,"validUntil":null}
        """;

    private static string Column(
        Guid course,
        string title) =>
        $$"""
        {"courseId":"{{course:D}}","title":"{{title}}","assignments":2,"compliantAssignments":1,
         "overdueAssignments":1,"complianceRate":0.5}
        """;

    private static string Row(
        Guid person,
        string? name,
        params string[] cells) =>
        $$"""{"personId":"{{person:D}}","name":{{JsonSerializer.Serialize(name)}},"jobFunction":"Pharmacist","cells":[{{string.Join(",", cells)}}]}""";

    private static string Matrix(
        IReadOnlyList<string> courses,
        IReadOnlyList<string> members,
        int totalCount,
        int page = 1,
        int pageSize = 20) =>
        $$"""
        {"courses":[{{string.Join(",", courses)}}],
         "members":{"items":[{{string.Join(",", members)}}],"totalCount":{{totalCount}},"page":{{page}},"pageSize":{{pageSize}}},
         "assignments":4,"compliantAssignments":1,"overdueAssignments":2,"openAssignments":1,"complianceRate":0.25}
        """;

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

    /// <summary>Stands in for the edge: answers every request with the one scripted answer and records what was asked.</summary>
    private sealed class StubEdge : HttpMessageHandler
    {
        private (HttpStatusCode Status, string Body) answer = (HttpStatusCode.InternalServerError, "no answer scripted");

        private Exception? failure;

        public List<SentRequest> Requests { get; } = [];

        public void Answer(
            HttpStatusCode status,
            string body) => answer = (status, body);

        public void Fail(Exception exception) => failure = exception;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var sentRequest = new SentRequest(
                request.Method,
                request.RequestUri!,
                request.Headers.Authorization?.ToString());
            Requests.Add(sentRequest);
            if (failure is not null) throw failure;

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
