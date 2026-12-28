using SmartSolutionsLab.PharmaTraining.Host;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace Microsoft.AspNetCore.Builder;

public static class AgentUiEndpoints
{
    extension(WebApplication app)
    {
        /// <summary>
        /// The agent panel's endpoint for this service's own agents (ADR-0017, amended), <c>POST /&lt;module&gt;/agents/{name}</c>, for signed-in callers:
        /// it reads the AG-UI input, sends the named agent's query through the dispatcher and streams the agent's updates back
        /// as AG-UI events. Beside it, <c>GET /&lt;module&gt;/agents</c> lists the agents' names, which the edge reads once at
        /// startup to forward the browser's <c>POST /agents/{name}</c> to the service that owns the agent, with a token of its
        /// own that <see cref="ApiAudiences.ListAgentsPolicy"/> admits here and nowhere else. Neither is described
        /// in the OpenAPI document: the panel speaks AG-UI, and the list is the edge's alone. Every run counts against the
        /// caller's <see cref="AgentRunLimits"/> (docs/adr/0059), since one run may call the model several times.
        /// A run's body is read up to <see cref="AgentRunLimits.MaxBodyBytes"/> and refused beyond it as too large (#683).
        /// </summary>
        public WebApplication MapAgentUi()
        {
            Ensure.That(app).IsNotNull();

            app.MapPost("/" + ServiceModule.Name + "/agents/{name}", AgentRuns.RunAsync)
                .RequireAuthorization()
                .RequireUserRateLimit(AgentRunLimits.Name)
                .LimitAgentRunBody()
                .ExcludeFromDescription();
            // The edge asks it at startup with its own token, whose audience admits this endpoint alone (#628).
            app.MapGet("/" + ServiceModule.Name + "/agents", (AgentConversations conversations) => conversations.Names)
                .RequireAuthorization(ApiAudiences.ListAgentsPolicy)
                .ExcludeFromDescription();
            return app;
        }
    }
}
