using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// GET /assistant/words/count, the endpoint that sends the assistant's tool count_words (docs/adr/0059), through the
/// edge: it requires a signed-in user and no policy, so visitor, who holds no role, gets the count and an anonymous
/// caller 401.
/// </summary>
public class AssistantWordCountTests(AspireFixture aspire)
{
    private static readonly Uri Count = new("/assistant/words/count?text=one%20two%20three", UriKind.Relative);

    [Fact]
    public async Task A_signed_in_user_without_a_role_gets_the_count()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("visitor");

        using var response = await client.GetAsync(Count, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        body.ShouldBe("3");
    }

    [Fact]
    public async Task An_anonymous_caller_is_unauthorized()
    {
        using var client = aspire.CreateHostClient();

        using var response = await client.GetAsync(Count, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
