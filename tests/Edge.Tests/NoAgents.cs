using System.Net;
using System.Text;

namespace SmartSolutionsLab.PharmaTraining.Edge.Tests;

/// <summary>
/// Every module's answer to the edge's <c>GET /&lt;module&gt;/agents</c> at startup: no agents. These tests run the edge
/// against a stand-in module service that has no agent table; the agent routes are covered by the integration tests.
/// </summary>
public sealed class NoAgents : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var httpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json"),
        };

        return Task.FromResult(httpResponseMessage);
    }
}
