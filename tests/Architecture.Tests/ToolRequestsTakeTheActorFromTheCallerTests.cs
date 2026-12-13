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

    [Fact]
    public void A_chosen_person_without_a_reason_fails_the_rule()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryChoosingWithoutAReason)}.Learner is [ChosenPerson] without a reason",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_chosen_persons_reason_names_its_handler()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryChoosingForAnotherHandler)}.Learner ",
            StringComparison.Ordinal)
            && violation.Contains(
                $"does not name {nameof(ProbeToolQueryChoosingForAnotherHandlerHandler)}",
                StringComparison.Ordinal));
    }

    [Fact]
    public void Every_message_about_a_chosen_person_quotes_its_reason()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations
            .Where(violation => violation.Contains(
                $"{nameof(ProbeToolQueryChoosingForAnotherHandler)}.Learner ",
                StringComparison.Ordinal))
            .ShouldAllBe(violation => violation.Contains(
                "[ChosenPerson(\"SomeOtherHandler checks the learner\")]",
                StringComparison.Ordinal));
        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryChoosingForAnotherHandler)}.Learner ",
            StringComparison.Ordinal));
    }

    [Fact]
    public void The_rule_suggests_a_reason_naming_the_handler()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingALearner)}.Learner ",
            StringComparison.Ordinal)
            && violation.Contains(
                $"[ChosenPerson(\"{nameof(ProbeToolQueryNamingALearnerHandler)} checks …\")]",
                StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Learner (Guid)")]
    [InlineData("Person (Guid)")]
    [InlineData("Member (Guid)")]
    [InlineData("Employee (Guid)")]
    [InlineData("Owner (Guid)")]
    [InlineData("ContactPerson (Guid)")]
    [InlineData("PharmacyMember (Guid)")]
    [InlineData("LearnerId (Guid)")]
    [InlineData("Caller (Guid)")]
    [InlineData("Approver (Option<Guid>)")]
    [InlineData("UserId (Guid)")]
    [InlineData("Manager (Guid)")]
    [InlineData("Editor (Guid)")]
    [InlineData("Author (Guid)")]
    [InlineData("Founder (Guid)")]
    public void A_guid_named_for_a_person_fails_the_rule(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingPeopleByGuid)}.{member} names a person",
            StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Learner (ProbeLearnerRef)")]
    [InlineData("Members (IReadOnlyList<Guid>)")]
    [InlineData("OwnerIds (IReadOnlyList<Guid>)")]
    [InlineData("People (IReadOnlyList<ProbeLearnerRef>)")]
    public void A_guid_value_object_or_a_list_named_for_a_person_fails_the_rule(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingPeopleByValueObject)}.{member} names a person",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_guid_not_named_for_a_person_passes_the_rule()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes());

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryNamingNoOne),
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

    [Theory]
    [InlineData("Subject (ProbePersonIdentifier)")]
    [InlineData("LearnerIdentifiers (IReadOnlyList<Guid>)")]
    [InlineData("OwnerIdentifier (Guid)")]
    public void A_person_named_as_an_identifier_fails_the_rule(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingPeopleByIdentifier)}.{member} names a person",
            StringComparison.Ordinal));
    }

    [Fact]
    public void Identifiers_marked_as_the_acting_and_chosen_persons_pass_the_rule()
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes());

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeToolQueryMarkingEveryIdentifier),
            StringComparison.Ordinal));
    }

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
