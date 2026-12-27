using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace Microsoft.AspNetCore.Builder;

public static class AgentRouteEndpoints
{
    extension(WebApplication app)
    {
        /// <summary>
        /// <c>POST /agents/{name}</c> for a name no service lists, for signed-in callers: 404, with the problem details and code
        /// the owning service answers an unknown agent with (<see cref="AgentNotFound"/>). Every name a service lists
        /// has a route of its own (AgentRoutes), which is more specific and wins.
        /// </summary>
        public WebApplication MapAgentRoutes()
        {
            Ensure.That(app).IsNotNull();

            var unknown = new AgentNotFound();
            app.MapPost("/agents/{name}", () => TypedResults.Problem(
                    title: unknown.Message,
                    statusCode: (int)unknown.Status,
                    extensions: new Dictionary<string, object?> { ["code"] = unknown.Code }))
                .RequireAuthorization()
                .ExcludeFromDescription();
            return app;
        }
    }
}
