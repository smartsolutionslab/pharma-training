using System.Globalization;
using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Endpoints;

/// <summary>
/// An id in the route that can be none, the empty Guid or no Guid at all, is refused as it is bound: 400
/// <c>invalid-argument</c>, before the use case runs. A well-formed id of nothing stays 404. Who is asking is checked
/// before the id: a token that names no person, and one without the role an erasure needs, answer 403 whatever the id.
/// </summary>
public class IdentifierBindingTests
{
    private const string Empty = "00000000-0000-0000-0000-000000000000";
    private const string Malformed = "not-a-guid";
    private const string Known = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";
    private const string Invitation = """{"email":"anna@example.org","jobFunction":"Pta","role":"Employee"}""";
    private const string Change = """{"jobFunction":"Pka","role":"Employee"}""";
    private const string Support = "support";

    /// <summary>Every route with an id: its method, its path with {0} for the id asked about, its body, and the role it needs.</summary>
    public static TheoryData<string, string, string?, string?> Routes => new()
    {
        { "GET", "/organisation/pharmacies/{0}", null, null },
        { "GET", "/organisation/pharmacies/{0}/members", null, null },
        { "DELETE", $"/organisation/pharmacies/{{0}}/members/{Known}", null, null },
        { "DELETE", $"/organisation/pharmacies/{Known}/members/{{0}}", null, null },
        { "PATCH", $"/organisation/pharmacies/{{0}}/members/{Known}", Change, null },
        { "PATCH", $"/organisation/pharmacies/{Known}/members/{{0}}", Change, null },
        { "GET", "/organisation/pharmacies/{0}/invitations", null, null },
        { "POST", "/organisation/pharmacies/{0}/invitations", Invitation, null },
        { "POST", $"/organisation/pharmacies/{{0}}/invitations/{Known}/renew", null, null },
        { "POST", $"/organisation/pharmacies/{Known}/invitations/{{0}}/renew", null, null },
        { "DELETE", $"/organisation/pharmacies/{{0}}/invitations/{Known}", null, null },
        { "DELETE", $"/organisation/pharmacies/{Known}/invitations/{{0}}", null, null },
        { "GET", "/organisation/erasures/{0}", null, Support },
        { "POST", "/organisation/erasures/{0}/steps/keycloak", null, Support },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task An_empty_id_is_an_invalid_argument(
        string method,
        string route,
        string? body,
        string? role)
    {
        var answer = await SendAsync(method, route, Empty, body, Guid.CreateVersion7(), role);

        answer.ShouldBe(new OrganisationHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task An_id_that_is_no_guid_is_an_invalid_argument(
        string method,
        string route,
        string? body,
        string? role)
    {
        var answer = await SendAsync(method, route, Malformed, body, Guid.CreateVersion7(), role);

        answer.ShouldBe(new OrganisationHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task An_unknown_id_is_not_found(
        string method,
        string route,
        string? body,
        string? role)
    {
        var answer = await SendAsync(method, route, Known, body, Guid.CreateVersion7(), role);

        var code = role is null ? "organisation.pharmacy-not-found" : "organisation.erasure-not-found";
        answer.ShouldBe(new OrganisationHost.Answer(HttpStatusCode.NotFound, code));
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task A_token_without_a_person_is_refused_before_an_empty_id(
        string method,
        string route,
        string? body,
        string? role)
    {
        var answer = await SendAsync(method, route, Empty, body, subject: null, role);

        answer.ShouldBe(new OrganisationHost.Answer(HttpStatusCode.Forbidden, "organisation.identity-incomplete"));
    }

    [Theory]
    [InlineData("GET", "/organisation/erasures/{0}")]
    [InlineData("POST", "/organisation/erasures/{0}/steps/keycloak")]
    public async Task A_person_without_the_support_role_is_refused_before_an_empty_id(
        string method,
        string route)
    {
        var answer = await SendAsync(method, route, Empty, body: null, Guid.CreateVersion7(), role: null);

        answer.Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<OrganisationHost.Answer> SendAsync(
        string method,
        string route,
        string id,
        string? body,
        Guid? subject,
        string? role)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await OrganisationHost.StartAsync(cancellationToken);
        var path = string.Format(CultureInfo.InvariantCulture, route, id);
        return await host.SendAsync(new HttpMethod(method), path, body, subject, role, cancellationToken);
    }
}
