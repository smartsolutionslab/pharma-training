using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.RateLimits;

namespace Microsoft.Extensions.DependencyInjection;

public static class UserRateLimitRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers a module's limit by its name, for its endpoints to name with <c>RequireUserRateLimit</c>, and the one
        /// <see cref="UserRateLimiter"/> every limit of the host counts in (docs/adr/0020). A name registered before stops
        /// the host, naming it.
        /// </summary>
        public IServiceCollection AddUserRateLimit(UserRateLimit limit)
        {
            Ensure.That(services).IsNotNull();
            Ensure.That(limit).IsNotNull();

            services.TryAddSingleton<UserRateLimiter>();

            // One registry per service collection, shared by every module the host adds.
            if (services.FirstOrDefault(service => service.ServiceType == typeof(UserRateLimits))?.ImplementationInstance is not UserRateLimits limits)
            {
                limits = new UserRateLimits();
                services.AddSingleton(limits);
            }

            var duplicate = limits.Register(limit);
            if (duplicate.HasValue) throw new InvalidOperationException(duplicate.Value);

            return services;
        }

        /// <summary>
        /// Registers each of a module's limits as <see cref="AddUserRateLimit"/> does, in the order given.
        /// </summary>
        public IServiceCollection AddUserRateLimits(IEnumerable<UserRateLimit> limits)
        {
            Ensure.That(services).IsNotNull();
            Ensure.That(limits).IsNotNull();

            foreach (var limit in limits)
            {
                services.AddUserRateLimit(limit);
            }

            return services;
        }
    }
}
