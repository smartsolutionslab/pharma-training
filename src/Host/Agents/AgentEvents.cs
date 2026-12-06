using AGUI.Abstractions;
using AGUI.Formatting;
using Microsoft.AspNetCore.Http.Features;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>AG-UI events as server-sent events, each written as soon as the agent produces it.</summary>
public sealed class AgentEvents(IAsyncEnumerable<BaseEvent> events) : IResult
{
    private static readonly SseEventStreamFormatter Formatter = new();

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        Ensure.That(httpContext).IsNotNull();

        httpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        httpContext.Response.ContentType = Formatter.MediaType;
        httpContext.Response.Headers.CacheControl = "no-cache";
        await Formatter.WriteAsync(events, httpContext.Response.Body, httpContext.RequestAborted);
    }
}
