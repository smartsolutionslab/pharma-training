using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace Microsoft.AspNetCore.Builder;

public static class AgentRunBodies
{
    extension(RouteHandlerBuilder endpoint)
    {
        /// <summary>
        /// Reads at most <see cref="AgentRunLimits.MaxBodyBytes"/> of a run's body (#683). Routing sets the request's
        /// <c>MaxRequestBodySize</c> to it before the endpoint runs, so Kestrel refuses a body with a larger
        /// <c>Content-Length</c> on the first read, before a byte of it is read, and one of unknown length on the read
        /// past it; that refusal is answered 413 <c>agents.run-too-large</c>, as a conversation beyond the bounds is.
        /// Chain it after the run budget, which counts the run first, whatever its body.
        /// </summary>
        public RouteHandlerBuilder LimitAgentRunBody()
        {
            Ensure.That(endpoint).IsNotNull();

            return endpoint
                .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AgentRunLimits.MaxBodyBytes))
                .AddEndpointFilter(new AgentRunBodyRefusal());
        }
    }
}
