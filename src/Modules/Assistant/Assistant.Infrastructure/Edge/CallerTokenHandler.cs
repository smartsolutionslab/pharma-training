using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>
/// Copies the bearer token of the HTTP request the agent runs in onto the call to the edge (#616 D10), so the owning
/// service authenticates and authorises the caller exactly as for the web app. <see cref="EdgeModules"/> sends nothing
/// without one; should a call get here without one all the same, it is refused here, never sent unauthenticated.
/// </summary>
public sealed class CallerTokenHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    private readonly IHttpContextAccessor accessor = accessor;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Ensure.That(request).IsNotNull();

        if (CallerBearer.Of(accessor) is not { } token)
        {
            throw new InvalidOperationException("A call to the edge needs the caller's bearer token.");
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        return base.SendAsync(request, cancellationToken);
    }
}
