using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Host.Agents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class AgentUiRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// The agents the modules registered by name, for <c>POST /agents/{name}</c>; a name two queries share, or one that
        /// is not lower kebab-case, stops the host, naming them. In Development, with <c>Agents:ModelStandIn</c> true (the
        /// AppHost's <c>model-stand-in</c> parameter, which only the tests set), the project's model of a host that runs
        /// agents is <see cref="StandInChatClient"/> instead of the provider's. The per-user limit on runs,
        /// <see cref="AgentRunLimits"/>, is registered here, read from <c>Agents:Limits</c>.
        /// </summary>
        public IServiceCollection AddAgentUi(
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            Ensure.That(services).IsNotNull();
            Ensure.That(configuration).IsNotNull();
            Ensure.That(environment).IsNotNull();

            List<AgentConversation> registered = [.. services
                .Where(service => service.ServiceType == typeof(AgentConversation) && service.ImplementationInstance is AgentConversation)
                .Select(service => (AgentConversation)service.ImplementationInstance!)];
            var conversations = AgentConversations.From(registered);
            if (conversations.Problems.Count > 0)
            {
                throw new InvalidOperationException("The modules' agents cannot be reached at POST /agents/{name}:" + Environment.NewLine + string.Join(
                    Environment.NewLine,
                    conversations.Problems));
            }

            services.AddSingleton(conversations);
            services.AddUserRateLimit(AgentRunLimits.From(configuration));
            // Only a host that runs agents answers through the stand-in: the others keep their model, so a test of their
            // own model use cases sees what it would see without the switch (docs/adr/0059).
            if (environment.IsDevelopment() && configuration.GetValue<bool>("Agents:ModelStandIn") && registered.Count > 0)
            {
                services.RemoveAll<IChatClient>();
                services.AddModelChatClient(_ => new StandInChatClient());
            }

            return services;
        }
    }
}
