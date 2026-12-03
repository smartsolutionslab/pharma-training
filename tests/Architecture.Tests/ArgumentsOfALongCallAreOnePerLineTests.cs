using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class ArgumentsOfALongCallAreOnePerLineTests
{
    [Theory]
    [InlineData("var access = await ComplianceAccess.RequireAsync(members, command.By, command.Pharmacy, Capability.AssignCourses, cancellationToken);")]
    [InlineData("refused.Add(new LearnerRefused(learner, AssignmentFailures.AlreadyActive(AssignmentErrors.AlreadyActive(learner, command.Course))));")]
    [InlineData("var assignment = Assignment.Assign(AssignmentId.New(), learner, command.Pharmacy, command.Course, command.DueDate, now);")]
    public void Two_or_more_arguments_on_a_line_longer_than_120_characters_fail_the_rule(string statement)
    {
        var source = $$"""
            namespace Probe;

            public static class Calls
            {
                public static async Task RunAsync()
                {
                    {{statement}}
                }
            }
            """;

        var violation = ArgumentsOfALongCallAreOnePerLine.Violations(
            "src/Probe/Calls.cs",
            source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Calls.cs:7");
    }

    [Fact]
    public void A_long_call_with_each_argument_on_a_line_of_its_own_passes_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Calls
            {
                public static async Task RunAsync()
                {
                    var access = await ComplianceAccess.RequireAsync(
                        members,
                        command.By,
                        command.Pharmacy,
                        Capability.AssignCourses,
                        cancellationToken);
                    refused.Add(new LearnerRefused(
                        learner,
                        AssignmentFailures.AlreadyActive(AssignmentErrors.AlreadyActive(learner, command.Course))));
                }
            }
            """;

        ArgumentsOfALongCallAreOnePerLine.Violations("src/Probe/Calls.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void A_call_that_fits_a_long_line_of_one_argument_or_an_attribute_stays_as_written()
    {
        const string source = """
            namespace Probe;

            public static class Calls
            {
                [InlineData("a rather long first value that goes on and on", "a second value just as long as the first one, or longer")]
                public static async Task RunAsync()
                {
                    var activeMembers = await members.ActiveMembersAsync(command.Pharmacy, learners, cancellationToken);
                    throw new InvalidOperationException("A message long enough to carry this line past one hundred and twenty characters.");
                }
            }
            """;

        ArgumentsOfALongCallAreOnePerLine.Violations("src/Probe/Calls.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void A_partly_wrapped_call_whose_arguments_still_share_a_long_line_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Calls
            {
                public static async Task RunAsync()
                {
                    var access = await ComplianceAccess.RequireAsync(
                        members, command.By, command.Pharmacy, Capability.AssignCourses, cancellationToken, anotherArgument, yetAnotherArgument);
                }
            }
            """;

        var violation = ArgumentsOfALongCallAreOnePerLine.Violations(
            "src/Probe/Calls.cs",
            source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Calls.cs:8");
    }

    [Fact]
    public void A_long_call_whose_closing_parenthesis_alone_moves_to_the_next_line_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Calls
            {
                public static async Task RunAsync()
                {
                    var access = await ComplianceAccess.RequireAsync(members, command.By, command.Pharmacy, Capability.AssignCourses, cancellationToken
                    );
                }
            }
            """;

        var violation = ArgumentsOfALongCallAreOnePerLine.Violations(
            "src/Probe/Calls.cs",
            source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Calls.cs:7");
    }

    [Fact]
    public void A_multi_line_argument_followed_by_another_on_a_short_line_passes_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Calls
            {
                public static void Run()
                {
                    builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
                    {
                        options.RecordException = true;
                    }, name);
                }
            }
            """;

        ArgumentsOfALongCallAreOnePerLine.Violations("src/Probe/Calls.cs", source).ShouldBeEmpty();
    }
}
