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
    [InlineData("Learner")]
    [InlineData("Person")]
    [InlineData("Member")]
    [InlineData("Employee")]
    [InlineData("Owner")]
    [InlineData("ContactPerson")]
    [InlineData("PharmacyMember")]
    [InlineData("LearnerId")]
    [InlineData("Caller")]
    [InlineData("Approver")]
    [InlineData("UserId")]
    [InlineData("Manager")]
    [InlineData("Editor")]
    [InlineData("Author")]
    [InlineData("Founder")]
    public void A_guid_named_for_a_person_fails_the_rule(string member)
    {
        var violations = new ToolRequestsTakeTheActorFromTheCaller().Violations(Probes()).ToList();

        violations.ShouldContain(violation => violation.Contains(
            $"{nameof(ProbeToolQueryNamingPeopleByGuid)}.{member} names a person",
            StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Learner")]
    [InlineData("Members")]
    [InlineData("OwnerIds")]
    [InlineData("People")]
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

    private static ArchitectureModel Probes() => ArchitectureModel.Of([typeof(ProbeAgentTools).Assembly], []);
}
