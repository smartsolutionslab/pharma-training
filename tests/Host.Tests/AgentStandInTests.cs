using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Host.Agents;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The tests' stand-in model (<c>Agents:ModelStandIn</c>, Development only) answers a host's agents. A host that runs none
/// keeps its own model, so its model use cases answer as they would without the switch: 503 model-not-configured in a
/// run without a model (docs/adr/0059).
/// </summary>
public class AgentStandInTests
{
    [Fact]
    public void A_host_with_an_agent_answers_through_the_stand_in()
    {
        var model = ModelAfterAgentUi(Environments.Development, standIn: true, withAgent: true);

        model.GetService<StandInChatClient>().ShouldNotBeNull();
    }

    [Fact]
    public void A_host_without_agents_keeps_its_model_although_the_stand_in_is_switched_on()
    {
        var model = ModelAfterAgentUi(Environments.Development, standIn: true, withAgent: false);

        model.GetService<StandInChatClient>().ShouldBeNull();
        model.GetService<FakeChatClient>().ShouldNotBeNull();
    }

    [Fact]
    public void Outside_development_a_host_with_an_agent_keeps_its_model()
    {
        var model = ModelAfterAgentUi(Environments.Production, standIn: true, withAgent: true);

        model.GetService<StandInChatClient>().ShouldBeNull();
    }

    private static IChatClient ModelAfterAgentUi(
        string environment,
        bool standIn,
        bool withAgent)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddModelChatClient(_ => new FakeChatClient("the project's model"));
        if (withAgent)
        {
            var agentConversation = new AgentConversation(
                "assistant",
                typeof(object),
                (_, _) => throw new InvalidOperationException("No run starts in this test."));
            services.AddSingleton(agentConversation);
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Agents:ModelStandIn"] = standIn ? "true" : "false" })
            .Build();
        services.AddAgentUi(configuration, new HostingEnvironment { EnvironmentName = environment });
        return services.BuildServiceProvider().GetRequiredService<IChatClient>();
    }
}
