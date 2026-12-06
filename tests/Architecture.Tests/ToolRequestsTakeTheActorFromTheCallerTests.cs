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

    [Theory]
    [InlineData(nameof(ProbeToolQueryChoosingWhoActs) + ".By (Guid) names who acts")]
    [InlineData(nameof(ProbeToolQueryChoosingWhoActs) + ".ApprovedBy (ProbePersonId) names who acts")]
    public void Who_acts_marked_as_a_chosen_person_still_fails_the_rule(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            member,
            StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(nameof(ProbeToolQueryHoldingTheLearnersGuid) + ".Learner (Guid)")]
    [InlineData(nameof(ProbeToolQueryListingLearners) + ".Learners (IReadOnlyList<ProbePersonId>)")]
    [InlineData(nameof(ProbeToolQueryWithAnOptionalCaller) + ".Caller (Option<ProbePersonId>)")]
    [InlineData(nameof(ProbeToolQueryNestingAPerson) + ".Filter.Person (ProbePersonId)")]
    [InlineData(nameof(ProbeToolQueryHoldingItself) + ".Earlier.By (Guid)")]
    public void A_person_held_as_a_guid_in_a_collection_an_option_or_a_nested_value_fails_the_rule_naming_its_path_and_shape(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            member,
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_tool_request_whose_guid_learner_is_bound_from_the_caller_and_whose_colleagues_are_chosen_passes_the_rule()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes());

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryMarkingEveryPerson),
            StringComparison.Ordinal));
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
