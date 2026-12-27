using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// On a pull request, ci.yml checks the format of the changed files and the coverage of the modules in scope alone
/// (#785, docs/adr/0067). These tests run its own steps: which modules the gate checks, on coverage reports written
/// here, that a module in scope without a report of its own fails, and what the format step asks for.
/// </summary>
public class ChecksFollowTheScopeTests
{
    private const string Modules = "SmartSolutionsLab.PharmaTraining.Modules";

    private const string Since = "github.event_name == 'pull_request' && 'HEAD^1' || ''";

    private const string Selection = "needs.changes.outputs.test-selection";

    /// <summary>
    /// The reports hold every assembly the architecture tests load, so one whose tests did not run shows no covered
    /// line: here Organisation's Domain and the Kernel. Only a module in scope counts, and everything in a full run or
    /// when no module is in scope.
    /// </summary>
    [Theory]
    [InlineData("partial", """["Learning"]""", """["--modules","Learning"]""", null)]
    [InlineData("partial", """["Learning","Catalog"]""", """["--modules","Learning,Catalog"]""", "Catalog.Domain: 50.0 %")]
    [InlineData("partial", """["Learning","Organisation"]""", """["--modules","Learning,Organisation"]""", "Organisation.Domain: 0.0 %")]
    [InlineData("partial", "[]", "[]", "Kernel: 0.0 %")]
    [InlineData("partial", "[]", "", "Kernel: 0.0 %")]
    [InlineData("full", """["Catalog","Learning","Organisation"]""", "[]", "Kernel: 0.0 %")]
    public async Task The_coverage_gate_checks_the_modules_in_scope_and_everything_in_a_full_run(
        string scope,
        string modules,
        string selection,
        string? tooLittle)
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            [".github/scripts/coverage-gate.proj"] = Read(".github/scripts/coverage-gate.proj"),
            ["tests/coverage.props"] = Read("tests/coverage.props"),
            ["coverage/Learning.Tests.cobertura.xml"] = Report($"{Modules}.Learning.Domain", covered: 2),
            ["coverage/Catalog.Tests.cobertura.xml"] = Report($"{Modules}.Catalog.Domain", covered: 1),
            ["coverage/Architecture.Tests.cobertura.xml"] = Report($"{Modules}.Organisation.Domain", covered: 0),
            ["coverage/Kernel.Tests.cobertura.xml"] = Report("SmartSolutionsLab.PharmaTraining.Kernel", covered: 0),
        };

        var (exitCode, output) = await StepAsync("backend", "Coverage gate", Scope(scope, modules, selection), files);

        (exitCode == 0).ShouldBe(tooLittle is null, output);
        output.ShouldContain("Learning.Domain: 100.0 %", Case.Sensitive, output);
        output.ShouldContain(tooLittle ?? string.Empty, Case.Sensitive, output);
        if (scope == "partial" && modules != "[]")
        {
            output.ShouldNotContain("Kernel", Case.Sensitive, output);
        }

        if (tooLittle is null)
        {
            output.ShouldNotContain("Organisation", Case.Sensitive, output);
        }
    }

    /// <summary>
    /// Without a module in scope, unit ran the projects of the changed or reading tests alone, and the architecture
    /// tests' report shows every module with hardly a line covered: there is nothing to check, and the step says so.
    /// </summary>
    [Fact]
    public async Task The_coverage_gate_has_nothing_to_check_when_only_test_sources_were_selected()
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            [".github/scripts/coverage-gate.proj"] = Read(".github/scripts/coverage-gate.proj"),
            ["tests/coverage.props"] = Read("tests/coverage.props"),
            ["coverage/Architecture.Tests.cobertura.xml"] = Report($"{Modules}.Organisation.Domain", covered: 0),
        };
        var scope = Scope("partial", "[]", """["--source","tests/Integration.Tests/HostTests.cs"]""");

        var (exitCode, output) = await StepAsync("backend", "Coverage gate", scope, files);

        exitCode.ShouldBe(0, output);
        output.ShouldContain("No module is in scope", Case.Sensitive, output);
    }

    /// <summary>
    /// The arguments test.sh gets: the modules in scope, the changed integration test classes and the tests under
    /// <c>tests/</c> that read a changed file. None means everything, as on a full run.
    /// </summary>
    [Theory]
    [InlineData("full", """["Catalog","Learning"]""", "[]", "[]", "[]")]
    [InlineData("partial", """["Catalog","Learning"]""", "[]", "[]", """["--modules","Catalog,Learning"]""")]
    [InlineData(
        "partial",
        """["Learning"]""",
        """["HostTests"]""",
        """["tests/Contracts.Tests/A.cs","web/app/src/b.test.ts"]""",
        """["--modules","Learning","--source","tests/Integration.Tests/HostTests.cs","--source","tests/Contracts.Tests/A.cs"]""")]
    [InlineData(
        "partial",
        "[]",
        """["HostTests"]""",
        "[]",
        """["--source","tests/Integration.Tests/HostTests.cs"]""")]
    [InlineData("partial", "[]", "[]", "[]", "[]")]
    public async Task Changes_selects_the_modules_and_the_test_sources_the_change_reaches(
        string scope,
        string modules,
        string classes,
        string readers,
        string expected)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal)
        {
            ["steps.affected.outputs.scope"] = scope,
            ["steps.affected.outputs.modules"] = modules,
            ["steps.affected.outputs.integration-classes"] = classes,
            ["steps.affected.outputs.doc-tests"] = readers,
        };

        var (exitCode, output) = await StepAsync("changes", "The test projects the change needs", values, []);

        exitCode.ShouldBe(0, output);
        output.ShouldContain($"test-selection={expected}\n", Case.Sensitive, output);
    }

    [Theory]
    [InlineData("[]", "--part unit")]
    [InlineData("""["--modules","Catalog,Learning"]""", "--modules Catalog,Learning --part unit")]
    public async Task Unit_runs_the_selected_test_projects_without_the_integration_tests(
        string selection,
        string expected)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal) { [Selection] = selection };
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            [".github/scripts/test.sh"] = """echo "$*" """,
        };

        var (exitCode, output) = await StepAsync("unit", "Test", values, files);

        exitCode.ShouldBe(0, output);
        output.Trim().ShouldBe(expected);
    }

    /// <summary>
    /// test.sh itself, on this repository, with a dotnet that only prints what it is asked: a module's own tests and
    /// the architecture tests run, those of a module it does not reach do not, and Integration.Tests, which the
    /// integration job runs, never does.
    /// </summary>
    [Theory]
    [InlineData("--modules Learning", "Architecture.Tests Learning.Tests", "Editorial.Tests Kernel Integration.Tests")]
    [InlineData("--source tests/Integration.Tests/HostTests.cs", "Architecture.Tests", "Learning.Tests Integration.Tests")]
    [InlineData("", "Architecture.Tests Learning.Tests Editorial.Tests Guards.Tests Rag.Tests", "Integration.Tests")]
    public async Task The_unit_part_runs_what_the_selection_reaches_and_never_the_integration_tests(
        string arguments,
        string runs,
        string leavesOut)
    {
        var tools = Directory.CreateTempSubdirectory("tools-").FullName;
        try
        {
            var script = $"""
                printf '%s\n' '#!/usr/bin/env bash' 'echo "dotnet $*"' > "$TOOLS/dotnet"
                chmod +x "$TOOLS/dotnet"
                PATH="$TOOLS:$PATH" bash .github/scripts/test.sh {arguments} --part unit
                """;
            var (exitCode, output) = await WorkflowSteps.RunBashAsync(
                Repository.Root,
                script,
                new(StringComparer.Ordinal) { ["TOOLS"] = tools });

            exitCode.ShouldBe(0, output);
            foreach (var project in runs.Split(' '))
            {
                output.ShouldContain($"/{project}.csproj -c Release", Case.Sensitive, output);
            }

            foreach (var project in leavesOut.Split(' '))
            {
                output.ShouldNotContain($"/{project}", Case.Sensitive, output);
            }
        }
        finally
        {
            Directory.Delete(tools, recursive: true);
        }
    }

    /// <summary>
    /// The gate checks what the reports hold, so a module that no report names would pass it unseen. Its own tests'
    /// report has to be there and to name it; the architecture tests' names every module and proves nothing.
    /// </summary>
    [Theory]
    [InlineData("partial", """["Learning"]""", "Learning", null)]
    [InlineData("partial", """["Catalog","Learning"]""", "Catalog Learning", null)]
    [InlineData("full", """["Catalog","Learning"]""", "Catalog Learning", null)]
    [InlineData("partial", "[]", "", null)]
    [InlineData("partial", """["Learning"]""", "", "Learning")]
    [InlineData("partial", """["Catalog","Learning"]""", "Catalog", "Learning")]
    [InlineData("full", """["Catalog","Learning"]""", "Learning", "Catalog")]
    [InlineData("full", "[]", "Learning", "names no module")]
    [InlineData("partial", "", "Learning", "no list")]
    public async Task Backend_fails_when_a_module_in_scope_left_no_report_of_its_own(
        string scope,
        string modules,
        string reported,
        string? named)
    {
        var files = reported.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(
            module => $"coverage/{module}.Tests.cobertura.xml",
            module => Report($"{Modules}.{module}.Domain", covered: 2),
            StringComparer.Ordinal);
        files["coverage/Architecture.Tests.cobertura.xml"] = Report($"{Modules}.Learning.Domain", covered: 0);

        var (exitCode, output) = await StepAsync(
            "backend",
            "Every module in scope left its report",
            Scope(scope, modules),
            files);

        (exitCode == 0).ShouldBe(named is null, output);
        output.ShouldContain(named ?? string.Empty, Case.Sensitive, output);
    }

    [Theory]
    [InlineData("SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain")]
    [InlineData("SmartSolutionsLab.PharmaTraining.Modules.LearningPaths.Domain")]
    [InlineData("SmartSolutionsLab.PharmaTraining.Modules.Learning.Api")]
    public async Task Backend_fails_when_a_modules_report_does_not_hold_what_the_gate_checks(string assembly)
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            ["coverage/Learning.Tests.cobertura.xml"] = Report(assembly, covered: 2),
        };

        var (exitCode, output) = await StepAsync(
            "backend",
            "Every module in scope left its report",
            Scope("partial", """["Learning"]"""),
            files);

        exitCode.ShouldNotBe(0, output);
        output.ShouldContain("Learning", Case.Sensitive, output);
    }

    /// <summary>
    /// A pull request's merge ref has the base branch as HEAD^1; any other event has none and checks all.
    /// </summary>
    [Theory]
    [InlineData("HEAD^1", "--verify-no-changes --since HEAD^1")]
    [InlineData("", "--verify-no-changes")]
    public async Task The_format_check_reads_the_changed_files_on_a_pull_request_and_everything_elsewhere(
        string since,
        string expected)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal) { [Since] = since };
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            [".github/scripts/format.sh"] = """echo "$*" """,
        };

        var (exitCode, output) = await StepAsync("unit", "Check formatting", values, files);

        exitCode.ShouldBe(0, output);
        output.Trim().ShouldBe(expected);
    }

    /// <summary>With one commit HEAD^1 does not exist, and the format check fails.</summary>
    [Fact]
    public void Unit_checks_out_the_commit_the_format_check_compares_with()
    {
        var checkout = Workflows.Steps(Job("unit")).First();

        Workflows.Scalar(Workflows.Value(checkout, "with"), "fetch-depth").ShouldBe("2");
    }

    private static Dictionary<string, string> Scope(
        string scope,
        string modules,
        string selection = "[]") => new(StringComparer.Ordinal)
        {
            ["needs.changes.outputs.scope"] = scope,
            ["needs.changes.outputs.modules"] = modules,
            [Selection] = selection,
        };

    private static string Read(string file) => File.ReadAllText(Path.Combine(Repository.Root, file));

    /// <summary>A coverage report of one assembly with two lines, of which <paramref name="covered"/> ran.</summary>
    private static string Report(
        string assembly,
        int covered) => $"""
        <coverage><packages><package name="{assembly}"><classes><class filename="/src/{assembly}.cs"><lines>
        <line number="1" hits="{(covered > 0 ? 1 : 0)}" /><line number="2" hits="{(covered > 1 ? 1 : 0)}" />
        </lines></class></classes></package></packages></coverage>
        """;

    private static YamlNode Job(string id)
    {
        var (workflow, problem) = Workflows.Load("ci.yml");
        workflow.ShouldNotBeNull(problem);
        return Workflows.Jobs(workflow).Single(job => job.Id == id).Job;
    }

    /// <summary>Runs a job's step in a directory that holds nothing but <paramref name="files"/>.</summary>
    private static async Task<(int ExitCode, string Output)> StepAsync(
        string job,
        string name,
        Dictionary<string, string> values,
        Dictionary<string, string> files)
    {
        var step = Workflows.Steps(Job(job)).SingleOrDefault(candidate => Workflows.Scalar(candidate, "name") == name);
        step.ShouldNotBeNull($"ci.yml's {job} has no step named {name}");

        var directory = Directory.CreateTempSubdirectory("checks-").FullName;
        try
        {
            foreach (var (file, content) in files)
            {
                var path = Path.Combine(directory, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, content);
            }

            var environment = WorkflowSteps.Filled(step, values);
            environment["GITHUB_OUTPUT"] = Path.Combine(directory, "output");
            return await WorkflowSteps.RunBashAsync(directory, Workflows.Scalar(step, "run")!, environment);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
