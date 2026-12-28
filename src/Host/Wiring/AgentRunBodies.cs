using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace Microsoft.AspNetCore.Builder;

public static class AgentRunBodies
{
    extension(RouteHandlerBuilder endpoint)
    {
        /// <summary>
        /// Takes at most <see cref="AgentRunLimits.MaxBodyBytes"/> of a run's body, and answers a larger one 413 with the
        /// code of a conversation that is too long. Chain it after the run budget, which counts the run first.
        /// </summary>
        public RouteHandlerBuilder LimitAgentRunBody()
        {
            Ensure.That(endpoint).IsNotNull();

            return endpoint.AddEndpointFilter(new AgentRunBodyRefusal());
        }
    }
}
