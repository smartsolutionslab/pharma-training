using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// The rule starts every service host and reads its endpoints; no host sends a probe's request, so every probe made a
/// tool is one no endpoint sends.
/// </summary>
public class EveryAgentToolRequestHasAnEndpointTests
{
    [Fact]
    public void A_confirmed_command_no_endpoint_sends_fails_the_rule_naming_it()
    {
        var violations = new EveryAgentToolRequestHasAnEndpoint().Violations(Probes()).ToList();

        var violation = violations
            .Where(candidate => candidate.Contains(
                typeof(ProbeConfirmedToolCommand).FullName!,
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain($".Sends<{nameof(ProbeConfirmedToolCommand)}>()");
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
