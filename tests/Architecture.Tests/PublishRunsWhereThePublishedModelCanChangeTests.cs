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
        "src/Modules/Directory.Build.props",
        "src/Modules/*/*.Application/*.Application.csproj",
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
        "src/Modules/Learning/Learning.Application/Learning.Application.csproj",
        "src/Modules/Compliance/Compliance.Application/Compliance.Application.csproj",
        "src/Modules/Learning/Learning.Infrastructure/Learning.Infrastructure.csproj",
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

    /// <summary>
    /// What the tree's files declare, where it matters: a consumer in its own file, classes named like no consumer, and
    /// a class named like one outside any module's Application, which the AppHost never reads.
    /// </summary>
    private static readonly Dictionary<string, string> Sources = new(StringComparer.Ordinal)
    {
        ["src/Modules/Learning/Learning.Application/Consumers/CourseVersionPublishedV3Consumer.cs"] =
            "public sealed class CourseVersionPublishedV3Consumer\n{\n}",
        ["src/Modules/Learning/Learning.Application/Commands/AssignCourse/AssignCourseHandler.cs"] =
            "public sealed class AssignCourseHandler\n{\n}",
        ["src/Modules/Compliance/Compliance.Application/Consumers/ConsumerGuards.cs"] =
            "internal static class ConsumerGuards\n{\n}",
        ["src/Modules/Learning/Learning.Domain/Assignments/Assignment.cs"] =
            "public sealed class Assignment\n{\n    private sealed class ProgressConsumer;\n}",
    };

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
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths),
            Tree,
            Read).ToList();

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

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            publish,
            Tree,
            Read).ToList();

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
            Tree,
            Read).ToList();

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
            Tree,
            Read).ToList();

        violations.ShouldBe([$"publish.yml's on.pull_request.paths pattern '{pattern}' holds more than literal characters, '/', '*' and '**'; this rule cannot read it."]);
    }

    [Fact]
    public void A_model_input_no_pattern_matches_is_refused_with_its_count_first_file_and_reason()
    {
        string[] tree = [.. Tree, "src/MigrationRunner/Migrations.cs"];

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths.Where(pattern => pattern != "src/MigrationRunner/**")),
            tree,
            Read).ToList();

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

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(paths),
            Tree,
            Read).ToList();

        violations.ShouldBe(["publish.yml's on.pull_request.paths pattern 'src/Modules/*/*.Application/**' matches 2 files the published model is not built from, such as src/Modules/Compliance/Compliance.Application/Consumers/ConsumerGuards.cs, src/Modules/Learning/Learning.Application/Commands/AssignCourse/AssignCourseHandler.cs."]);
    }

    // They name each module's Application assembly (AssemblyName), which the AppHost reads the consumers of.
    [Theory]
    [InlineData(
        "src/Modules/Directory.Build.props",
        "miss 1 file of the modules' build settings, such as src/Modules/Directory.Build.props: ")]
    [InlineData(
        "src/Modules/*/*.Application/*.Application.csproj",
        "miss 2 files that are a module's Application project, such as src/Modules/Compliance/Compliance.Application/Compliance.Application.csproj: ")]
    public void A_module_build_file_that_names_the_Application_assembly_no_pattern_matches_is_refused(
        string pattern,
        string missed)
    {
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths.Where(candidate => candidate != pattern)),
            Tree,
            Read).ToList();

        var violation = violations.ShouldHaveSingleItem();
        violation.ShouldStartWith($"publish.yml's on.pull_request.paths {missed}");
        violation.ShouldContain("AssemblyName");
    }

    // The AppHost takes a consumer by its class's name, whatever its file is called (MessagingTopology).
    [Theory]
    [InlineData(
        "src/Modules/Catalog/Catalog.Application/Consumers/CourseVersionRetiredV1Consumer.Retired.cs",
        "public sealed partial class CourseVersionRetiredV1Consumer\n{\n}",
        "the consumer CourseVersionRetiredV1Consumer")]
    [InlineData(
        "src/Modules/Learning/Learning.Application/Assignments/AssignmentReactions.cs",
        "public static class AssignmentReactions\n{\n    internal sealed class CourseRetiredConsumer(IDispatcher dispatcher)\n    {\n    }\n}",
        "the consumer CourseRetiredConsumer")]
    [InlineData(
        "src/Modules/Certification/Certification.Application/Retirement.cs",
        "public class CourseRetiredConsumer;\n\npublic abstract partial class CertificateRevokedConsumer<TMessage>\n{\n}",
        "the consumers CourseRetiredConsumer, CertificateRevokedConsumer")]
    public void A_consumer_declared_in_a_file_no_pattern_matches_is_refused_naming_the_file_and_the_type(
        string file,
        string source,
        string declared)
    {
        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths),
            [.. Tree, file],
            path => path == file ? source : Read(path)).ToList();

        var violation = violations.ShouldHaveSingleItem();
        violation.ShouldStartWith($"publish.yml's on.pull_request.paths miss {file}, which declares {declared}: ");
        violation.ShouldContain("Service Bus subscription");
    }

    // A record is a class to the AppHost (MessagingTopology), positional or not, written record or record class.
    [Theory]
    [InlineData("public sealed record AccountDeletedConsumer(IDispatcher Dispatcher);")]
    [InlineData("public sealed record AccountDeletedConsumer\n{\n    public void Handle(AccountDeletedV1 message)\n    {\n    }\n}")]
    [InlineData("public sealed record class AccountDeletedConsumer(IDispatcher Dispatcher);")]
    public void A_consumer_declared_as_a_record_is_refused_naming_the_file_and_the_type(string source)
    {
        const string file = "src/Modules/Organisation/Organisation.Application/Erasure/ErasureReactions.cs";

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths),
            [.. Tree, file],
            path => path == file ? source : Read(path)).ToList();

        var violation = violations.ShouldHaveSingleItem();
        violation.ShouldStartWith($"publish.yml's on.pull_request.paths miss {file}, which declares the consumer AccountDeletedConsumer: ");
        violation.ShouldContain("Service Bus subscription");
    }

    // A record struct is no class, so the AppHost takes none as a consumer, whatever its name.
    [Theory]
    [InlineData("public record struct ErasureProgressConsumer(int Remaining);")]
    [InlineData("public readonly record struct ErasureProgressConsumer(int Remaining);")]
    public void A_record_struct_named_like_a_consumer_is_not_refused(string source)
    {
        const string file = "src/Modules/Organisation/Organisation.Application/Erasure/ErasureProgress.cs";

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish(FinalPaths),
            [.. Tree, file],
            path => path == file ? source : Read(path)).ToList();

        violations.ShouldBeEmpty();
    }

    [Fact]
    public void A_pattern_that_matches_a_file_declaring_a_consumer_is_not_refused()
    {
        const string file = "src/Modules/Catalog/Catalog.Application/Consumers/CourseVersionRetiredV1Consumer.Retired.cs";
        const string source = "public sealed partial class CourseVersionRetiredV1Consumer\n{\n}";

        var violations = PublishRunsWhereThePublishedModelCanChange.Violations(
            Publish([.. FinalPaths, "src/Modules/*/*.Application/**/*Consumer.*.cs"]),
            [.. Tree, file],
            path => path == file ? source : Read(path)).ToList();

        violations.ShouldBeEmpty();
    }

    /// <summary>A file of the tree's text: what <see cref="Sources"/> holds for it, or nothing.</summary>
    private static string Read(string file) => Sources.GetValueOrDefault(file, string.Empty);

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
