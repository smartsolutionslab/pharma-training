using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Endpoints;

/// <summary>
/// A pharmacy that can be no identifier, the empty Guid or no Guid at all, is refused as it is bound: 400
/// <c>invalid-argument</c>, before any use case runs. A well-formed id of nothing stays what Compliance says of it.
/// </summary>
public class IdentifierBindingTests
{
    private const string Empty = "00000000-0000-0000-0000-000000000000";
    private const string Unknown = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";
    private const string MyOpenCourses = "/assistant/my-open-courses?pharmacyId={0}";
    private const string OverdueCourses = "/assistant/pharmacies/{0}/overdue-courses";
    private const string Assignments = "/assistant/pharmacies/{0}/assignments";
    private const string Assignment = """{"courseTitle":"Hygiene","learners":["Anna Schmidt"],"dueDate":"2027-03-31"}""";

    [Theory]
    [InlineData("GET", MyOpenCourses, Empty, null)]
    [InlineData("GET", MyOpenCourses, "not-a-guid", null)]
    [InlineData("GET", MyOpenCourses, "", null)]
    [InlineData("GET", OverdueCourses, Empty, null)]
    [InlineData("GET", OverdueCourses, "not-a-guid", null)]
    [InlineData("POST", Assignments, Empty, Assignment)]
    [InlineData("POST", Assignments, "not-a-guid", Assignment)]
    public async Task A_pharmacy_that_is_no_identifier_is_an_invalid_argument(
        string method,
        string route,
        string pharmacy,
        string? body)
    {
        var answer = await SendAsync(method, route.Replace("{0}", pharmacy, StringComparison.Ordinal), body);

        answer.ShouldBe(new AssistantHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [InlineData(Empty)]
    [InlineData("not-a-guid")]
    public async Task A_question_whose_pharmacy_is_no_identifier_is_an_invalid_argument(string pharmacy)
    {
        var body = $$"""{"question":"Was ist Händehygiene?","pharmacyId":"{{pharmacy}}"}""";

        var answer = await SendAsync("POST", "/assistant/answers", body);

        answer.ShouldBe(new AssistantHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [InlineData("""{"question":"Was ist Händehygiene?"}""")]
    [InlineData("""{"question":"Was ist Händehygiene?","pharmacyId":null}""")]
    [InlineData($$"""{"question":"Was ist Händehygiene?","pharmacyId":"{{Unknown}}"}""")]
    public async Task A_question_without_a_pharmacy_or_with_an_unknown_one_is_answered(string body)
    {
        var answer = await SendAsync("POST", "/assistant/answers", body);

        answer.ShouldBe(new AssistantHost.Answer(HttpStatusCode.OK, null));
    }

    [Theory]
    [InlineData("GET", MyOpenCourses, null)]
    [InlineData("GET", OverdueCourses, null)]
    [InlineData("POST", Assignments, Assignment)]
    public async Task An_unknown_pharmacy_is_not_found(
        string method,
        string route,
        string? body)
    {
        var answer = await SendAsync(method, route.Replace("{0}", Unknown, StringComparison.Ordinal), body);

        answer.ShouldBe(new AssistantHost.Answer(HttpStatusCode.NotFound, "assistant.module-not-found"));
    }

    private static async Task<AssistantHost.Answer> SendAsync(
        string method,
        string path,
        string? body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AssistantHost.StartAsync(cancellationToken);
        return await host.SendAsync(new HttpMethod(method), path, body, cancellationToken);
    }
}
