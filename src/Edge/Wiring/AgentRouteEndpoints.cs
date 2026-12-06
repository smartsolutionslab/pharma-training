using System.Net;

namespace Microsoft.AspNetCore.Builder;

public static class AgentRouteEndpoints
{
    extension(WebApplication app)
    {
        /// <summary>
        /// <c>POST /agents/{name}</c> for a name no service lists, for signed-in users: 404, with the problem details and code
        /// the owning service answers an unknown agent with. Every name a service lists has a route of its own (AgentRoutes),
        /// which is more specific and wins.
        /// </summary>
        public WebApplication MapAgentRoutes()
        {
            Ensure.That(app).IsNotNull();

            app.MapPost("/agents/{name}", (string name) => TypedResults.Problem(
                    title: $"There is no agent named '{name}'.",
                    statusCode: (int)HttpStatusCode.NotFound,
                    extensions: new Dictionary<string, object?> { ["code"] = "agents.not-found" }))
                .RequireAuthorization()
                .ExcludeFromDescription();
            return app;
        }
    }
}
