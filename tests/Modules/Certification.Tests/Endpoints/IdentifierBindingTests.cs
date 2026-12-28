using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Endpoints;

/// <summary>
/// An id in a route that can be no identifier, the empty Guid or no Guid at all, is refused as it is bound: 400
/// <c>invalid-argument</c>, before any use case runs. A well-formed id of nothing stays 404.
/// </summary>
public class IdentifierBindingTests
{
    private const string Empty = "00000000-0000-0000-0000-000000000000";
    private const string Unknown = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    [Theory]
    [InlineData("GET", "/certification/pharmacies/{0}/retention-period", null)]
    [InlineData("PUT", "/certification/pharmacies/{0}/retention-period", """{"years":7}""")]
    [InlineData("PUT", "/certification/pharmacies/{0}/retention-period", """{"years":31}""")]
    [InlineData("GET", "/certification/pharmacies/{0}/certificates/export?from=2025-01-01&to=2025-12-31", null)]
    [InlineData("GET", "/certification/certificates/{0}/pdf", null)]
    public async Task An_empty_id_is_an_invalid_argument(
        string method,
        string route,
        string? body)
    {
        var answer = await SendAsync(method, route, Empty, body);

        answer.ShouldBe(new CertificationHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [InlineData("GET", "/certification/pharmacies/{0}/retention-period", null)]
    [InlineData("PUT", "/certification/pharmacies/{0}/retention-period", """{"years":7}""")]
    [InlineData("GET", "/certification/pharmacies/{0}/certificates/export?from=2025-01-01&to=2025-12-31", null)]
    [InlineData("GET", "/certification/certificates/{0}/pdf", null)]
    public async Task An_id_that_is_no_guid_is_an_invalid_argument(
        string method,
        string route,
        string? body)
    {
        var answer = await SendAsync(method, route, "not-a-guid", body);

        answer.ShouldBe(new CertificationHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Theory]
    [InlineData("GET", "/certification/pharmacies/{0}/retention-period", null, "certification.pharmacy-not-found")]
    [InlineData("PUT", "/certification/pharmacies/{0}/retention-period", """{"years":7}""", "certification.pharmacy-not-found")]
    [InlineData("GET", "/certification/pharmacies/{0}/certificates/export", null, "certification.pharmacy-not-found")]
    [InlineData("GET", "/certification/certificates/{0}/pdf", null, "certification.certificate-not-found")]
    public async Task An_unknown_id_is_not_found(
        string method,
        string route,
        string? body,
        string code)
    {
        var answer = await SendAsync(method, route, Unknown, body);

        answer.ShouldBe(new CertificationHost.Answer(HttpStatusCode.NotFound, code));
    }

    private static async Task<CertificationHost.Answer> SendAsync(
        string method,
        string route,
        string id,
        string? body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await CertificationHost.StartAsync(cancellationToken);
        var path = route.Replace("{0}", id, StringComparison.Ordinal);
        return await host.SendAsync(new HttpMethod(method), path, body, Guid.CreateVersion7(), cancellationToken);
    }
}
