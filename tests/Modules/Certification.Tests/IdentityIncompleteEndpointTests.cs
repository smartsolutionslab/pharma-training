using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Endpoints;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests;

/// <summary>
/// A token that names no person is answered 403 <c>certification.identity-incomplete</c> by every endpoint that acts
/// for the caller, before anything of the request is bound: an id that can be none is not told from any other.
/// </summary>
public class IdentityIncompleteEndpointTests
{
    [Theory]
    [InlineData("GET", "/certification/pharmacies/019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70/retention-period", null)]
    [InlineData("PUT", "/certification/pharmacies/019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70/retention-period", """{"years":5}""")]
    [InlineData("PUT", "/certification/pharmacies/00000000-0000-0000-0000-000000000000/retention-period", """{"years":31}""")]
    [InlineData("GET", "/certification/pharmacies/019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70/certificates/export", null)]
    [InlineData("GET", "/certification/certificates/019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70/pdf", null)]
    [InlineData("GET", "/certification/me/certificates", null)]
    public async Task A_token_without_a_person_is_refused_as_identity_incomplete(
        string method,
        string path,
        string? body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await CertificationHost.StartAsync(cancellationToken);

        var answer = await host.SendAsync(new HttpMethod(method), path, body, subject: null, cancellationToken);

        answer.ShouldBe(new CertificationHost.Answer(HttpStatusCode.Forbidden, "certification.identity-incomplete"));
    }
}
