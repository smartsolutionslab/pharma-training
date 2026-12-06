using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class ToolRequestsTakeTheActorFromTheCallerTests
{
    [Fact]
    public void A_tool_request_whose_acting_people_are_not_marked_fails_the_rule_naming_each()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.Count(violation => violation.Contains(
            nameof(ProbeToolQueryTakingTheActorFromTheModel),
            StringComparison.Ordinal)).ShouldBe(2);
        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryTakingTheActorFromTheModel)}.By ",
            StringComparison.Ordinal));
        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryTakingTheActorFromTheModel)}.ApprovedBy ",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_person_a_tool_request_names_otherwise_must_be_bound_from_the_caller_or_marked_as_chosen()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingALearner)}.Learner ",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_tool_request_whose_acting_people_are_marked_passes_the_rule()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes());

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryTakingTheActorFromTheCaller),
            StringComparison.Ordinal));
        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolCommand),
            StringComparison.Ordinal));
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
