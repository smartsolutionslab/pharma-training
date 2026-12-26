using SmartSolutionsLab.PharmaTraining.Host;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace Microsoft.Extensions.DependencyInjection;

public static class Authentication
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// JWT bearer tokens issued by the Keycloak realm at Authentication:Authority, for either audience of
        /// <see cref="ApiAudiences"/>. Every endpoint that requires authorization without a policy of its own, and every
        /// module route, requires a signed-in user whose token carries the API audience; only the list of a service's
        /// agents admits the edge's own token, through <see cref="ApiAudiences.ListAgentsPolicy"/> (#628).
        /// </summary>
        public IServiceCollection AddKeycloakAuthentication(
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            Ensure.That(configuration).IsNotNull();
            Ensure.That(environment).IsNotNull();

            var authority = configuration["Authentication:Authority"]
                ?? throw new InvalidOperationException("Authentication:Authority is missing; the AppHost provides it in development.");

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.Authority = authority;
                    options.TokenValidationParameters.ValidAudiences = [ApiAudiences.Api, ApiAudiences.Agents];
                    options.RequireHttpsMetadata = !environment.IsDevelopment();
                });
            services.AddAuthorization(options =>
            {
                options.DefaultPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .RequireClaim("aud", ApiAudiences.Api)
                    .Build();
                options.AddPolicy(
                    ApiAudiences.ListAgentsPolicy,
                    policy => policy.RequireAuthenticatedUser().RequireClaim(
                        "aud",
                        ApiAudiences.Api,
                        ApiAudiences.Agents));
            }).AddPersonRequirement();

            return services;
        }
    }
}
