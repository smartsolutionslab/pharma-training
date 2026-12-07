using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class VectorIndexesHoldWhatEveryCallerMaySeeTests
{
    private const string Undeclared = $"indexes into {nameof(ProbeLibraryDbContext)}'s embeddings without [IndexesWhatEveryCallerMaySee]";

    [Fact]
    public void A_type_that_indexes_in_an_async_method_without_the_declaration_fails_the_rule()
    {
        var violations = Violations();

        violations
            .Where(violation => violation.Contains(
                nameof(ProbeUnmarkedIndexer),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain($"{nameof(ProbeUnmarkedIndexer)} {Undeclared}");
    }

    [Fact]
    public void A_type_that_replaces_what_a_key_prefix_holds_without_the_declaration_fails_the_rule()
    {
        var violations = Violations();

        violations
            .Where(violation => violation.Contains(
                nameof(ProbeUnmarkedReplacer),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain($"{nameof(ProbeUnmarkedReplacer)} {Undeclared}");
    }

    [Fact]
    public void A_type_that_indexes_inside_a_lambda_fails_the_rule_under_its_own_name_not_the_closures()
    {
        var violations = Violations();

        violations
            .Where(violation => violation.Contains(
                nameof(ProbeLambdaIndexer),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain($"{nameof(ProbeLambdaIndexer)} {Undeclared}");
        violations.ShouldNotContain(violation => violation.Contains(
            "<>",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_declaration_without_a_reason_fails_the_rule()
    {
        var violations = Violations();

        violations
            .Where(violation => violation.Contains(
                nameof(ProbeBlankReasonIndexer),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldContain($"{nameof(ProbeBlankReasonIndexer)} is [IndexesWhatEveryCallerMaySee] without a reason");
    }

    [Fact]
    public void A_type_that_declares_why_every_caller_may_see_what_it_indexes_passes_the_rule()
    {
        var violations = Violations();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeMarkedIndexer),
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_type_that_only_searches_passes_the_rule()
    {
        var violations = Violations();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeSearcher),
            StringComparison.Ordinal));
    }

    [Fact]
    public void The_reason_is_the_one_the_declaration_names()
    {
        var declaration = typeof(ProbeMarkedIndexer)
            .GetCustomAttributes(typeof(IndexesWhatEveryCallerMaySeeAttribute), inherit: false)
            .Cast<IndexesWhatEveryCallerMaySeeAttribute>()
            .ShouldHaveSingleItem();

        declaration.Reason.ShouldBe("Probe chapters are public");
    }

    private static List<string> Violations() => new VectorIndexesHoldWhatEveryCallerMaySee()
        .Violations(ArchitectureModel.Of([typeof(ProbeLibraryDbContext).Assembly], []))
        .ToList();
}
