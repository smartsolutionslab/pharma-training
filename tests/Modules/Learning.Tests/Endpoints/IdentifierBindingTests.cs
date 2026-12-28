using System.Globalization;
using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Endpoints;

/// <summary>
/// An id that can be none, the empty Guid or no Guid at all, is refused as it is bound: 400 <c>invalid-argument</c>,
/// before the use case runs and so before the caller's membership is read (docs/adr/0017, D3), whoever asks. A
/// well-formed id keeps its answer: 403 <c>learning.membership-missing</c> for a caller who is no active member, whether
/// Learning holds it or not, and not found for a member. A token that names no person is refused before the id.
/// </summary>
public class IdentifierBindingTests
{
    private const string Empty = "00000000-0000-0000-0000-000000000000";
    private const string Malformed = "not-a-guid";
    private const string Known = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";
    private const string ReadSession = "/learning/sessions/{0}";
    private const string ReportProgress = "/learning/sessions/{0}/progress";
    private const string ReadMedia = "/learning/media/{0}";
    private const string Progress = $$"""{"chapterId":"{{Known}}","percent":50}""";
    private const string MembershipMissing = "learning.membership-missing";
    private const string SessionNotFound = "learning.session-not-found";

    private static readonly Guid Stranger = Guid.Parse("019ab0c4-0009-7d21-9c4b-2e5f8a1d3b70");

    private static readonly LearningHost.Answer InvalidArgument = new(HttpStatusCode.BadRequest, "invalid-argument");

    /// <summary>Every route with an id, {0} standing for it, asked by a member, a former member and someone who never was one.</summary>
    public static TheoryData<string, string, string?, Guid> RoutesAndCallers
    {
        get
        {
            var data = new TheoryData<string, string, string?, Guid>();
            foreach (var caller in new[] { LearningHost.Member, LearningHost.FormerMember, Stranger })
            {
                data.Add("GET", ReadSession, null, caller);
                data.Add("POST", ReportProgress, Progress, caller);
                data.Add("GET", ReadMedia, null, caller);
            }

            return data;
        }
    }

    /// <summary>Everyone who is no active member.</summary>
    public static TheoryData<Guid> NonMembers => [LearningHost.FormerMember, Stranger];

    [Theory]
    [MemberData(nameof(RoutesAndCallers))]
    public async Task An_empty_id_is_an_invalid_argument_whoever_asks(
        string method,
        string route,
        string? body,
        Guid caller)
    {
        var answer = await SendAsync(method, route, Empty, body, caller);

        answer.ShouldBe(InvalidArgument);
    }

    [Theory]
    [MemberData(nameof(RoutesAndCallers))]
    public async Task An_id_that_is_no_guid_is_an_invalid_argument_whoever_asks(
        string method,
        string route,
        string? body,
        Guid caller)
    {
        var answer = await SendAsync(method, route, Malformed, body, caller);

        answer.ShouldBe(InvalidArgument);
    }

    [Fact]
    public async Task Starting_the_empty_version_is_an_invalid_argument_for_a_member() =>
        (await StartAsync(Empty, LearningHost.Member)).ShouldBe(InvalidArgument);

    [Theory]
    [MemberData(nameof(NonMembers))]
    public async Task Starting_the_empty_version_is_an_invalid_argument_for_a_non_member(Guid caller) =>
        (await StartAsync(Empty, caller)).ShouldBe(InvalidArgument);

    [Theory]
    [InlineData("GET", ReadSession, null, SessionNotFound)]
    [InlineData("POST", ReportProgress, Progress, SessionNotFound)]
    [InlineData("GET", ReadMedia, null, "learning.chapter-not-found")]
    public async Task An_unknown_id_is_not_found_for_a_member(
        string method,
        string route,
        string? body,
        string code)
    {
        var answer = await SendAsync(method, route, Known, body, LearningHost.Member);

        answer.ShouldBe(new LearningHost.Answer(HttpStatusCode.NotFound, code));
    }

    [Theory]
    [MemberData(nameof(NonMembers))]
    public async Task A_well_formed_session_id_is_refused_to_a_non_member_whether_learning_holds_it_or_not(Guid caller)
    {
        var refused = new LearningHost.Answer(HttpStatusCode.Forbidden, MembershipMissing);

        foreach (var id in new[] { Known, LearningHost.AnothersSession.ToString() })
        {
            (await SendAsync("GET", ReadSession, id, body: null, caller)).ShouldBe(refused);
            (await SendAsync("POST", ReportProgress, id, Progress, caller)).ShouldBe(refused);
        }
    }

    [Theory]
    [MemberData(nameof(NonMembers))]
    public async Task Starting_an_unknown_version_is_refused_to_a_non_member(Guid caller)
    {
        var refused = new LearningHost.Answer(HttpStatusCode.Forbidden, MembershipMissing);

        (await StartAsync(Known, caller)).ShouldBe(refused);
    }

    [Theory]
    [InlineData("GET", ReadSession, null)]
    [InlineData("POST", ReportProgress, Progress)]
    [InlineData("GET", ReadMedia, null)]
    [InlineData("POST", "/learning/sessions", $$"""{"courseVersionId":"{{Empty}}"}""")]
    public async Task A_token_without_a_person_is_refused_before_an_empty_id(
        string method,
        string route,
        string? body)
    {
        var answer = await SendAsync(method, route, Empty, body, subject: null);

        answer.ShouldBe(new LearningHost.Answer(HttpStatusCode.Forbidden, "learning.identity-incomplete"));
    }

    private static Task<LearningHost.Answer> StartAsync(
        string version,
        Guid caller) =>
        SendAsync("POST", "/learning/sessions", version, $$"""{"courseVersionId":"{{version}}"}""", caller);

    private static async Task<LearningHost.Answer> SendAsync(
        string method,
        string route,
        string id,
        string? body,
        Guid? subject)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await LearningHost.StartAsync(cancellationToken);
        var path = string.Format(CultureInfo.InvariantCulture, route, id);
        return await host.SendAsync(new HttpMethod(method), path, body, subject, cancellationToken);
    }
}
