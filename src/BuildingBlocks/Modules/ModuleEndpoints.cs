using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Http;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;

public static class ModuleEndpoints
{
    extension(RouteGroupBuilder group)
    {
        /// <summary>Maps one module's endpoints into the route group the module was given; a refusal to retry later answers <c>Retry-After</c> (<see cref="RetryAfterHeaderFilter"/>).</summary>
        public RouteGroupBuilder MapModuleEndpoints<TModule>()
            where TModule : IModule
        {
            Ensure.That(group).IsNotNull();

            group.WithMetadata(new MappedByModule(typeof(TModule).Assembly));
            group.RequireAuthorization().RequireAPerson();
            group.AddEndpointFilter<RetryAfterHeaderFilter>();
            group.MapEndpointsIn(typeof(TModule).Assembly);
            return group;
        }
    }
}
