using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class OnlyQueriesAreAgentToolsTests
{
    [Fact]
    public void A_command_made_a_tool_fails_the_rule_naming_it_and_the_confirmation_it_needs()
    {
        var violation = new OnlyQueriesAreAgentTools().Violations(Probes()).ShouldHaveSingleItem();

        violation.ShouldContain(typeof(ProbeToolCommand).FullName!);
        violation.ShouldContain("confirmation");
        violation.ShouldContain("docs/adr/0059");
    }

    [Fact]
    public void A_query_made_a_tool_passes_the_rule()
    {
        var violations = new OnlyQueriesAreAgentTools().Violations(Probes());

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryTakingTheActorFromTheCaller),
            StringComparison.Ordinal));
        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryTakingTheActorFromTheModel),
            StringComparison.Ordinal));
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
