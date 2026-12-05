using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class GuardClausesStandOnOneLineTests
{
    [Theory]
    [InlineData("return Failure(InvoiceFailures.NotFound(id));")]
    [InlineData("return;")]
    [InlineData("throw new InvalidOperationException(\"The invoice is gone.\");")]
    public void A_braced_guard_that_fits_on_one_line_fails_the_rule(string jump)
    {
        var source = $$"""
            namespace Probe;

            public static class Guards
            {
                public static object Run(bool missing)
                {
                    if (missing)
                    {
                        {{jump}}
                    }

                    return 1;
                }
            }
            """;

        var violation = GuardClausesStandOnOneLine.Violations("src/Probe/Guards.cs", source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Guards.cs:7");
        violation.ShouldContain($"if (missing) {jump}");
    }

    [Fact]
    public void A_braced_continue_or_break_in_a_loop_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Guards
            {
                public static void Run(int[] numbers)
                {
                    foreach (var number in numbers)
                    {
                        if (number < 0)
                        {
                            continue;
                        }

                        if (number > 100)
                        {
                            break;
                        }
                    }
                }
            }
            """;

        GuardClausesStandOnOneLine.Violations("src/Probe/Guards.cs", source).Count().ShouldBe(2);
    }

    [Fact]
    public void A_guard_on_one_line_passes_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Guards
            {
                public static object Run(bool missing)
                {
                    if (missing) return Failure(InvoiceFailures.NotFound(id));

                    return 1;
                }
            }
            """;

        GuardClausesStandOnOneLine.Violations("src/Probe/Guards.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void A_guard_too_long_for_one_line_keeps_its_braces()
    {
        const string source = """
            namespace Probe;

            public static class Guards
            {
                public static object Run(Command command, Day today)
                {
                    if (command.DueDate.Value > today.Value.AddYears(AssignCourse.MaximumYearsAhead))
                    {
                        return Failure(AssignmentFailures.DueDateTooFar(command.DueDate, AssignCourse.MaximumYearsAhead));
                    }

                    return 1;
                }
            }
            """;

        GuardClausesStandOnOneLine.Violations("src/Probe/Guards.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void An_if_with_an_else_more_than_one_statement_a_comment_or_no_jump_keeps_its_braces()
    {
        const string source = """
            namespace Probe;

            public static class Guards
            {
                public static object Run(bool missing, List<int> seen)
                {
                    if (missing)
                    {
                        return 0;
                    }
                    else if (seen.Count == 0)
                    {
                        return 2;
                    }

                    if (seen.Count > 3)
                    {
                        seen.Clear();
                        return 3;
                    }

                    if (seen.Count > 2)
                    {
                        // Two are enough.
                        return 4;
                    }

                    if (seen.Count > 1)
                    {
                        seen.Clear();
                    }

                    return 1;
                }
            }
            """;

        GuardClausesStandOnOneLine.Violations("src/Probe/Guards.cs", source).ShouldBeEmpty();
    }
}
