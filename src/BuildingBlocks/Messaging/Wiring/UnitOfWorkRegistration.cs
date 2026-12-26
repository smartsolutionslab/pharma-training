using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class UnitOfWorkRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the module's unit of work: the class in its Infrastructure project implementing I&lt;Module&gt;UnitOfWork.
        /// It takes its dependencies by constructor: the event metadata it stamps on published events, registered
        /// here once, and the time from TimeProvider, which the host's service defaults register; a module's tests that
        /// register only the module get the system clock.
        /// </summary>
        public IServiceCollection AddModuleUnitOfWork(Type module)
        {
            Ensure.That(module).IsNotNull();
            var registrations = ModuleAssemblies.Of(module, "Infrastructure").GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false })
                .SelectMany(type => type.GetInterfaces()
                    .Where(contract => contract != typeof(IUnitOfWork) && typeof(IUnitOfWork).IsAssignableFrom(contract))
                    .Select(contract => (contract, type)));

            services.TryAddSingleton(TimeProvider.System);
            services.TryAddScoped<IntegrationEventMetadata>();
            foreach (var (contract, implementation) in registrations)
            {
                services.AddScoped(contract, implementation);
            }

            return services;
        }
    }
}
