using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// A pull request publishes only when it changes a file the published model is built from (#783). The rule reads
/// <c>on.pull_request.paths</c> as GitHub does, so its matcher is tested against GitHub's reading of a pattern, and the
/// rule against a tree with a file of every kind.
/// </summary>
public class PublishRunsWhereThePublishedModelCanChangeTests
{
    /// <summary>The paths #783 settled on.</summary>
    private static readonly string[] FinalPaths =
    [
        "src/AppHost/**",
        "src/Services/**",
        "src/Edge/**",
        "src/MigrationRunner/**",
        "src/Contracts/**",
        "src/Modules/*/*.Application/**/*Consumer.cs",
        "Directory.*",
        "global.json",
        "aspire.config.json",
        ".github/workflows/publish.yml",
        ".github/workflows/deploy.yml",
        ".github/scripts/check-deploy-*",
    ];

    private static readonly string[] Tree =
    [
        "src/AppHost/AppHost.cs",
        "src/AppHost/Wiring/Messaging.cs",
        "src/Services/Learning/Host/Host.csproj",
        "src/Edge/Program.cs",
        "src/MigrationRunner/Program.cs",
        "src/Contracts/Learning/CourseAssignedV1.cs",
        "src/Modules/Learning/Learning.Application/Consumers/CourseVersionPublishedV3Consumer.cs",
        "src/Modules/Learning/Learning.Application/Commands/AssignCourse/AssignCourseHandler.cs",
        "src/Modules/Compliance/Compliance.Application/Consumers/ConsumerGuards.cs",
        "src/Modules/Learning/Learning.Domain/Assignments/Assignment.cs",
        "src/Modules/Directory.Build.props",
        "src/Kernel/Result.cs",
        "src/DemoSeeder/Program.cs",
        "Directory.Build.props",
        "Directory.Packages.props",
        "global.json",
        "aspire.config.json",
        ".github/workflows/publish.yml",
        ".github/workflows/deploy.yml",
        ".github/workflows/ci.yml",
        ".github/scripts/check-deploy-parameters.sh",
        ".github/scripts/check-commits.sh",
        "web/app/src/main.ts",
        "README.md",
    ];

    [Theory]
    [InlineData("src/Modules/*/*.Application/**/*Consumer.cs", "src/Modules/Learning/Learning.Application/Consumers/Enrolments/CourseVersionPublishedV3Consumer.cs")]
    [InlineData("src/Modules/*/*.Application/**/*Consumer.cs", "src/Modules/Catalog/Catalog.Application/CourseVersionRetiredV1Consumer.cs")]
    [InlineData("**/README.md", "README.md")]
    [InlineData("**/README.md", "docs/adr/README.md")]
    [InlineData("src/AppHost/**", "src/AppHost/Wiring/Messaging.cs")]
    [InlineData("Directory.*", "Directory.Packages.props")]
    [InlineData(".github/scripts/check-deploy-*", ".github/scripts/check-deploy-parameters.sh")]
    public void A_pattern_matches_what_GitHub_matches(
        string pattern,
        string path) =>
        PublishRunsWhereThePublishedModelCanChange.Matches(pattern, path).ShouldBeTrue();

    [Theory]
    [InlineData("src/Modules/*/*.Application/**/*Consumer.cs", "src/Modules/Compliance/Compliance.Application/Consumers/ConsumerGuards.cs")]
    [InlineData("src/Modules/*/*.Application/**/*Consumer.cs", "src/Modules/Learning/Learning.Infrastructure/Consumers/CourseVersionPublishedV3Consumer.cs")]
    [InlineData("src/Modules/*/*.Application/**/*Consumer.cs", "src/Modules/Learning/Nested/Learning.Application/Consumers/CourseVersionPublishedV3Consumer.cs")]
    [InlineData("Directory.*", "src/Modules/Directory.Build.props")]
    [InlineData("global.json", "src/global.json")]
    [InlineData("global.json", "global-json")]
    [InlineData("src/Edge/**", "src/EdgeCases/Program.cs")]
    public void A_pattern_does_not_match_what_GitHub_does_not_match(
        string pattern,
        string path) =>
        PublishRunsWhereThePublishedModelCanChange.Matches(pattern, path).ShouldBeFalse();

    [Fact]
    public void The_final_paths_hold_for_a_tree_with_a_file_of_every_kind()
    {
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(Publish(FinalPaths), Tree).ToList();

        violations.ShouldBeEmpty();
    }

    [Fact]
    public void A_pull_request_without_paths_is_the_only_violation_reported()
    {
        var publish = Parse("""
            name: publish
            on:
              push:
                branches: [develop]
              pull_request:
            jobs: {}
            """);

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(publish, Tree).ToList();

        violations.ShouldBe(["publish.yml's on.pull_request has no paths list, so every pull request publishes; list the files the published model is built from in on.pull_request.paths."]);
    }

    [Theory]
    [InlineData("branches: [main, release]", "on.push.branches is [main, release]")]
    [InlineData("branches: [main]\n    paths: [src/AppHost/**]", "on.push has paths;")]
    [InlineData("branches: [main]\n    paths-ignore: [docs/**]", "on.push has paths-ignore;")]
    public void A_push_that_does_not_publish_every_commit_of_main_alone_is_refused(
        string push,
        string shown)
    {
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(push, FinalPaths),
            Tree).ToList();

        violations.ShouldHaveSingleItem().ShouldContain(shown);
    }

    [Theory]
    [InlineData("src/AppHost/**/*.{cs,json}")]
    [InlineData("!docs/**")]
    [InlineData("src/Edge/?rogram.cs")]
    public void A_pattern_with_more_than_literal_characters_and_wildcards_is_refused(string pattern)
    {
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish([.. FinalPaths, pattern]),
            Tree).ToList();

        violations.ShouldBe([$"publish.yml's on.pull_request.paths pattern '{pattern}' holds more than literal characters, '/', '*' and '**'; this rule cannot read it."]);
    }

    [Fact]
    public void A_model_input_no_pattern_matches_is_refused_with_its_count_first_file_and_reason()
    {
        string[] tree = [.. Tree, "src/MigrationRunner/Migrations.cs"];

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths.Where(pattern => pattern != "src/MigrationRunner/**")),
            tree).ToList();

        var violation = violations.ShouldHaveSingleItem();
        violation.ShouldStartWith("publish.yml's on.pull_request.paths miss 2 files under src/MigrationRunner/, such as src/MigrationRunner/Migrations.cs: ");
        violation.ShouldContain("the migrations job");
    }

    [Fact]
    public void A_pattern_that_matches_a_module_file_other_than_a_consumer_is_refused()
    {
        var paths = FinalPaths.Select(pattern => pattern.Replace(
            "/**/*Consumer.cs",
            "/**",
            StringComparison.Ordinal));

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(Publish(paths), Tree).ToList();

        violations.ShouldBe(["publish.yml's on.pull_request.paths pattern 'src/Modules/*/*.Application/**' matches 2 files the published model is not built from, such as src/Modules/Compliance/Compliance.Application/Consumers/ConsumerGuards.cs, src/Modules/Learning/Learning.Application/Commands/AssignCourse/AssignCourseHandler.cs."]);
    }

    private static YamlNode Publish(IEnumerable<string> paths) => Publish("branches: [main]", paths);

    /// <summary>
    /// A publish.yml whose <c>on.push</c> holds <paramref name="push"/> and whose pull requests take
    /// <paramref name="paths"/>.
    /// </summary>
    private static YamlNode Publish(
        string push,
        IEnumerable<string> paths) => Parse($$"""
        name: publish
        on:
          push:
            {{push}}
          pull_request:
            paths:
        {{string.Join('\n', paths.Select(pattern => $"      - '{pattern}'"))}}
        jobs: {}
        """);

    private static YamlNode Parse(string yaml)
    {
        var stream = new YamlStream();
        using var reader = new StringReader(yaml);
        stream.Load(reader);
        return stream.Documents[0].RootNode;
    }
}
