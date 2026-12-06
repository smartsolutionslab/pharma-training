using System.Net;
using Microsoft.Extensions.Hosting;

namespace SmartSolutionsLab.PharmaTraining.Edge.Tests;

/// <summary>
/// The edge's own client gets tokens of the audience <c>pharma-training-agents</c>, which only a service's list of agents
/// admits (#628): a token of that audience is valid, but the edge's own endpoints refuse it, as a user's token passes them.
/// </summary>
public class EdgeClientAudienceTests
{
    [Fact]
    public async Task A_token_of_the_agents_audience_is_refused_by_the_edges_own_endpoints()
    {
        await using var edge = await EdgeHost.WithoutTheAppAsync(Environments.Development);
        using var client = edge.CreateClient();

        using var response = await client.SendAsync(
            Requests.Data("/me", TestTokens.For("service-account-pharma-training-edge", "pharma-training-agents")),
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(
            HttpStatusCode.Forbidden,
            $"GET /me with a token of the agents audience answered {(int)response.StatusCode}; the token is valid, so it should be forbidden, not unauthenticated.");
    }
}
