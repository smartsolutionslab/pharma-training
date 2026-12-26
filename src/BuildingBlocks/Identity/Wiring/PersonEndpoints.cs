using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;

namespace Microsoft.AspNetCore.Builder;

public static class PersonEndpoints
{
    extension<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        /// <summary>
        /// Requires the caller's token to name a person (<see cref="SubjectClaims.SubjectId"/>) and to meet the default
        /// policy, checked by authorization before the endpoint binds its parameters. Every module's group requires it.
        /// </summary>
        public TBuilder RequireAPerson()
        {
            // ASP.NET Core leaves the default policy out once an endpoint carries a policy object, so this one includes it.
            builder.Add(endpoint =>
            {
                var options = endpoint.ApplicationServices.GetRequiredService<IOptions<AuthorizationOptions>>();
                endpoint.Metadata.Add(
                    new AuthorizationPolicyBuilder(options.Value.DefaultPolicy)
                        .AddRequirements(TokenNamesAPerson.Instance)
                        .Build());
            });
            return builder.RequireAuthorization();
        }
    }
}
