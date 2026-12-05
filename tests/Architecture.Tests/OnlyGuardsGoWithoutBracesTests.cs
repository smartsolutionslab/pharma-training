using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class OnlyGuardsGoWithoutBracesTests
{
    [Theory]
    [InlineData("if (ready) Save();")]
    [InlineData("foreach (var item in items) Process(item);")]
    [InlineData("for (var index = 0; index < 3; index++) Process(index);")]
    [InlineData("while (ready) Save();")]
    [InlineData("do Save(); while (ready);")]
    [InlineData("using (var scope = Open()) Save();")]
    [InlineData("lock (gate) Save();")]
    public void A_body_without_braces_that_is_not_a_guard_fails_the_rule(string statement)
    {
        var source = $$"""
            namespace Probe;

            public static class Bodies
            {
                public static void Run()
                {
                    {{statement}}
                }
            }
            """;

        var violation = OnlyGuardsGoWithoutBraces.Violations("src/Probe/Bodies.cs", source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Bodies.cs:7");
    }

    [Fact]
    public void A_jump_without_braces_in_an_if_with_an_else_or_under_an_else_is_not_a_guard()
    {
        const string source = """
            namespace Probe;

            public static class Bodies
            {
                public static int Run(bool ready, bool late)
                {
                    if (ready) return 1;
                    else
                    {
                        Save();
                    }

                    if (late)
                    {
                        Save();
                    }
                    else if (ready) return 2;

                    return 3;
                }
            }
            """;

        var violations = OnlyGuardsGoWithoutBraces.Violations("src/Probe/Bodies.cs", source).ToList();

        violations.Count.ShouldBe(2);
        violations[0].ShouldContain("src/Probe/Bodies.cs:7");
        violations[1].ShouldContain("src/Probe/Bodies.cs:17");
    }

    [Fact]
    public void Guards_braced_bodies_else_if_chains_stacked_usings_and_using_declarations_pass_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Bodies
            {
                public static int Run(int[] numbers, bool missing)
                {
                    if (missing) return 0;
                    if (numbers.Length == 0) throw new InvalidOperationException("No numbers.");
                    using var scope = Open();
                    using (var first = Open())
                    using (var second = Open())
                    {
                        Save();
                    }

                    foreach (var number in numbers)
                    {
                        if (number < 0) continue;
                        if (number > 100) break;
                        Process(number);
                    }

                    if (missing)
                    {
                        Save();
                    }
                    else if (numbers.Length > 1)
                    {
                        Save();
                    }
                    else
                    {
                        Process(1);
                    }

                    return 1;
                }
            }
            """;

        OnlyGuardsGoWithoutBraces.Violations("src/Probe/Bodies.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void A_guard_without_braces_on_a_line_longer_than_120_characters_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Bodies
            {
                public static string Run(bool missing)
                {
                    if (missing) return "A message long enough to carry this guard's line past one hundred and twenty characters, and on.";

                    return "found";
                }
            }
            """;

        var violation = OnlyGuardsGoWithoutBraces.Violations("src/Probe/Bodies.cs", source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/Bodies.cs:7");
        violation.ShouldContain("120");
    }

    [Fact]
    public void A_guard_without_braces_that_spans_two_lines_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class Bodies
            {
                public static string Run(bool missing)
                {
                    if (missing)
                        return "missing";

                    return "found";
                }
            }
            """;

        OnlyGuardsGoWithoutBraces.Violations(
            "src/Probe/Bodies.cs",
            source).ShouldHaveSingleItem().ShouldContain("src/Probe/Bodies.cs:7");
    }

    [Fact]
    public void A_guard_without_braces_of_exactly_120_characters_passes_the_rule()
    {
        var guard = "if (missing) return \"" + new string('x', 120 - 8 - "if (missing) return \"\";".Length) + "\";";
        var source = $$"""
            namespace Probe;

            public static class Bodies
            {
                public static string Run(bool missing)
                {
                    {{guard}}

                    return "found";
                }
            }
            """;

        (8 + guard.Length).ShouldBe(120);
        OnlyGuardsGoWithoutBraces.Violations("src/Probe/Bodies.cs", source).ShouldBeEmpty();
    }
}
