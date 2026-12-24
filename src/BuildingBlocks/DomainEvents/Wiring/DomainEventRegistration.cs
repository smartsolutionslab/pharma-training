using SmartSolutionsLab.PharmaTraining.BuildingBlocks.DomainEvents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class DomainEventRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers every domain-event reaction the dispatcher delivers to in the module's Application assembly.</summary>
        public IServiceCollection AddModuleDomainEventReactions(Type module)
        {
            Ensure.That(module).IsNotNull();
            foreach (var registration in DomainEventReactions.In(ModuleAssemblies.Of(module, "Application")))
            {
                services.TryAddScoped(registration.Reaction);
                services.AddSingleton(registration);
            }

            return services;
        }
    }
}
