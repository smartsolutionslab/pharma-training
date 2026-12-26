using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A service host reads at most 1 MiB of a body on a route without a cap of its own (#750): through the edge, a body that
/// declares a larger length is refused with 413 before the route binds it, where Kestrel's default would have let the
/// route read up to 30 000 000 bytes and answer it itself. Editorial's course creation has no cap of its own and refuses
/// a title this long only once it has read the body.
/// </summary>
[Trait("Module", "Editorial")]
public class ServiceBodyLimitTests(AspireFixture aspire)
{
    private const int Limit = 1_048_576;

    private static readonly Uri Courses = new("/editorial/courses", UriKind.Relative);

    [Fact]
    public async Task A_body_over_one_mebibyte_on_a_route_without_a_cap_of_its_own_is_refused_as_too_large()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var content = new StringContent(
            Course(Limit + 1),
            Encoding.UTF8,
            "application/json");

        using var response = await editor.PostAsync(Courses, content, cancellationToken);

        response.StatusCode.ShouldBe(
            HttpStatusCode.RequestEntityTooLarge,
            await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task A_body_of_one_mebibyte_is_read_by_the_route()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var content = new StringContent(
            Course(Limit),
            Encoding.UTF8,
            "application/json");

        using var response = await editor.PostAsync(Courses, content, cancellationToken);

        // The route read the body and refused the title itself, as it does any title too long.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemCode>(cancellationToken);
        problem.ShouldNotBeNull().Code.ShouldBe("editorial.invalid-course-title");
    }

    /// <summary>A course creation whose title makes its body exactly that many bytes of UTF-8.</summary>
    private static string Course(int bytes)
    {
        var empty = """{"title":""}""";
        var body = $$"""{"title":"{{new string('a', bytes - Encoding.UTF8.GetByteCount(empty))}}"}""";
        Encoding.UTF8.GetByteCount(body).ShouldBe(bytes);
        return body;
    }

    private sealed record ProblemCode(string Code);
}
