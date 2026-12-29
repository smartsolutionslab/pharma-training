using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Wolverine;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A consumer that needs longer than Wolverine's 60-second default says so with <c>[ConsumerTimeout]</c>
/// (<c>src/BuildingBlocks/Messaging</c>), which only <see cref="ConsumerTimeoutPolicy"/> turns into its chain's timeout.
/// A service host whose messaging lost the policy would cancel such a consumer after 60 seconds, so every host's Wolverine
/// options are read, without starting it, and must hold the policy.
/// </summary>
public sealed class EveryServiceHostAppliesConsumerTimeouts : IArchitectureRule
{
    public string Description => "Every service host applies [ConsumerTimeout] through ConsumerTimeoutPolicy.";

    public RuleScope Scope(ArchitectureModel model) => ServiceHostEntryPoints.Scope;

    /// <summary>Wolverine options without the policy.</summary>
    public RuleProbe Probe => RuleProbe.Configuring(services => services.AddSingleton(new WolverineOptions()));

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. model.ServiceHosts
            .Where(entryPoint => !AppliesConsumerTimeouts(model, entryPoint))
            .Select(entryPoint => "src/Services/" + entryPoint.Assembly.GetName().Name!.Split('.')[^2] + "/Host does not apply [ConsumerTimeout]: its Wolverine options hold no ConsumerTimeoutPolicy (UseConsumerTimeouts()).")];
    }

    private static bool AppliesConsumerTimeouts(
        ArchitectureModel model,
        Type entryPoint)
    {
        var host = model.HostsOf([entryPoint], Environments.Production).Single();
        var services = new ServiceCollection().AddSingleton(host.GetRequiredService<WolverineOptions>());
        model.Configure(services);
        using var configured = services.BuildServiceProvider();
        return configured.GetRequiredService<WolverineOptions>().Policies.OfType<ConsumerTimeoutPolicy>().Any();
    }
}
