using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class OnlyQueriesAreAgentToolsTests
{
    [Fact]
    public void A_command_made_a_tool_fails_the_rule_naming_it_and_the_confirmation_it_needs()
    {
        var violation = new OnlyQueriesAreAgentTools().Violations(Probes())
            .Where(candidate => candidate.Contains(
                typeof(ProbeToolCommand).FullName!,
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();

        violation.ShouldContain("confirmation");
        violation.ShouldContain("ForConfirmedCommand");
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

    [Fact]
    public void A_query_made_a_confirmed_command_fails_the_rule_naming_it_and_the_way_a_query_is_made_a_tool()
    {
        var violation = new OnlyQueriesAreAgentTools().Violations(Probes())
            .Where(candidate => candidate.Contains(
                typeof(ProbeConfirmedToolQuery).FullName!,
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();

        violation.ShouldContain("ForConfirmedCommand");
        violation.ShouldContain("docs/adr/0059");
    }

    [Fact]
    public void A_command_made_a_tool_behind_the_panels_confirmation_passes_the_rule_that_reads_confirmed_commands()
    {
        var violations = new OnlyQueriesAreAgentTools().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            typeof(ProbeConfirmedToolQuery).FullName!,
            StringComparison.Ordinal));
        violations.ShouldNotContain(violation => violation.Contains(
            typeof(ProbeConfirmedToolCommand).FullName!,
            StringComparison.Ordinal));
    }

    [Fact]
    public void The_rule_describes_the_confirmed_way_a_command_becomes_a_tool()
    {
        var description = new OnlyQueriesAreAgentTools().Description;

        description.ShouldContain("ForConfirmedCommand");
        description.ShouldContain("docs/adr/0059");
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
