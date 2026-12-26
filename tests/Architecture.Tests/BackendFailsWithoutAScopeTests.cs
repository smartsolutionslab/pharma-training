using System.Diagnostics;
using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// <see cref="BackendFailsWithoutAScope"/> on workflows written here, each a variant of ci.yml's shape (#782,
/// docs/adr/0066): changes runs affected.sh, unit and integration run only on its backend output, and backend needs all
/// three, runs always() and fails in its first step unless changes succeeded. And ci.yml's own step that computes the
/// scope, run as the runner runs it: when it narrows a run, and when everything runs; and backend's own steps that say
/// whether the test jobs did what the scope asked for (#784).
/// </summary>
public partial class BackendFailsWithoutAScopeTests
{
    /// <summary>backend's step that reads changes' result; a variant gives it an <c>if:</c>.</summary>
    private const string ScopeStep = "      - name: The scope was computed";

    /// <summary>The condition unit and integration run on in <see cref="Current"/>.</summary>
    private const string IntegrationGate = """
          integration:
            runs-on: ubuntu-latest
            needs: changes
            if: ${{ needs.changes.outputs.backend == 'true' }}
        """;

    private const string None = "[]";

    private const string Learning = """["Learning"]""";

    private const string UnitReader = """["tests/Architecture.Tests/Rules/ReadmeRule.cs"]""";

    private const string IntegrationReader = """["tests/Integration.Tests/ErrorCodeCatalog.cs"]""";

    private const string Current = """
        on: pull_request
        jobs:
          changes:
            runs-on: ubuntu-latest
            outputs:
              backend: ${{ steps.affected.outputs.backend }}
            steps:
              - id: affected
                run: bash .github/scripts/affected.sh HEAD^1 >> "$GITHUB_OUTPUT"
          unit:
            runs-on: ubuntu-latest
            needs: changes
            if: ${{ needs.changes.outputs.backend == 'true' }}
            steps:
              - run: dotnet test
          integration:
            runs-on: ubuntu-latest
            needs: changes
            if: ${{ needs.changes.outputs.backend == 'true' }}
            steps:
              - run: dotnet test
          backend:
            runs-on: ubuntu-latest
            needs: [changes, unit, integration]
            if: ${{ always() }}
            steps:
              - name: The scope was computed
                env:
                  CHANGES: ${{ needs.changes.result }}
                run: test "$CHANGES" = success
              - name: Coverage gate
                if: needs.changes.outputs.backend == 'true'
                run: dotnet msbuild coverage-gate.proj
        """;

    /// <summary>
    /// A repository whose HEAD^1 and HEAD hold a stand-in for affected.sh, which says whether it was asked for a full
    /// run or for a diff to a base.
    /// </summary>
    private const string TwoCommits = """
        git init --quiet
        mkdir -p .github/scripts
        echo 'if [ "$1" = --full ]; then echo scope=full; else echo "scope=partial of $1"; fi' > .github/scripts/affected.sh
        git add --all
        git -c user.name=Test -c user.email=test@example.invalid commit --quiet --message base
        git -c user.name=Test -c user.email=test@example.invalid commit --quiet --allow-empty --message change
        """;

    [Fact]
    public void The_shape_ci_yml_has_passes_the_rule() => Violations(Current).ShouldBeEmpty();

    /// <summary>
    /// The step that reads changes' result is what fails backend when the scope could not be computed. Under any
    /// condition but <c>always()</c> alone, one that a failed or skipped changes can make false, the step may be skipped
    /// and backend passes; the rule names the step and its condition.
    /// </summary>
    [Theory]
    [InlineData("needs.changes.outputs.backend == 'true'")]
    [InlineData("${{ needs.changes.outputs.backend == 'true' }}")]
    [InlineData("needs.changes.result == 'success'")]
    [InlineData("always() && needs.changes.outputs.backend == 'true'")]
    [InlineData("success()")]
    [InlineData("${{ !cancelled() }}")]
    public void A_scope_step_that_runs_only_under_a_condition_fails_the_rule(string condition)
    {
        var workflow = Current.Replace(ScopeStep, $"{ScopeStep}\n        if: {condition}", StringComparison.Ordinal);

        var violation = Violations(workflow).ShouldHaveSingleItem(condition);

        violation.ShouldContain("The scope was computed", Case.Sensitive, violation);
        violation.ShouldContain("needs.changes.result", Case.Sensitive, violation);
        violation.ShouldContain(condition, Case.Sensitive, violation);
        violation.ShouldContain("always()", Case.Sensitive, violation);
    }

    /// <summary>A step that continues on error cannot fail backend, whatever it reads.</summary>
    [Fact]
    public void A_scope_step_that_continues_on_error_fails_the_rule()
    {
        var workflow = Current.Replace(
            ScopeStep,
            $"{ScopeStep}\n        continue-on-error: true",
            StringComparison.Ordinal);

        var violation = Violations(workflow).ShouldHaveSingleItem();

        violation.ShouldContain("The scope was computed", Case.Sensitive, violation);
        violation.ShouldContain("needs.changes.result", Case.Sensitive, violation);
        violation.ShouldContain("continue-on-error: true", Case.Sensitive, violation);
    }

    [Fact]
    public void A_scope_step_that_does_not_continue_on_error_passes_the_rule()
    {
        var workflow = Current.Replace(
            ScopeStep,
            $"{ScopeStep}\n        continue-on-error: false",
            StringComparison.Ordinal);

        Violations(workflow).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("always()")]
    [InlineData("${{ always() }}")]
    public void A_scope_step_that_runs_always_passes_the_rule(string condition)
    {
        var workflow = Current.Replace(ScopeStep, $"{ScopeStep}\n        if: {condition}", StringComparison.Ordinal);

        Violations(workflow).ShouldBeEmpty(condition);
    }

    /// <summary>
    /// backend runs under <c>always()</c> alone: combined with another condition, a failed or skipped changes can make
    /// it false, and a skipped required check counts as passed.
    /// </summary>
    [Theory]
    [InlineData("${{ always() && needs.changes.result == 'success' }}")]
    [InlineData("always() && needs.changes.outputs.backend == 'true'")]
    [InlineData("${{ !cancelled() }}")]
    public void A_backend_that_runs_only_under_a_condition_fails_the_rule(string condition)
    {
        var workflow = Current.Replace("    if: ${{ always() }}\n", $"    if: {condition}\n", StringComparison.Ordinal);
        workflow.ShouldNotBe(Current, condition);

        var violation = Violations(workflow).ShouldHaveSingleItem(condition);

        violation.ShouldContain("ci.yml: backend has no `if: ${{ always() }}`", Case.Sensitive, condition);
    }

    [Theory]
    [InlineData("always()")]
    [InlineData("${{always()}}")]
    public void A_backend_that_runs_always_passes_the_rule(string condition)
    {
        var workflow = Current.Replace("    if: ${{ always() }}\n", $"    if: {condition}\n", StringComparison.Ordinal);

        Violations(workflow).ShouldBeEmpty(condition);
    }

    /// <summary>Each variant replaces one piece of <see cref="Current"/>, and the rule names what it broke.</summary>
    [Theory]
    [InlineData("no job runs the script", ".github/scripts/affected.sh", ".github/scripts/scope.sh", "ci.yml: no job runs .github/scripts/affected.sh")]
    [InlineData("backend does not run always()", "    if: ${{ always() }}\n", "", "ci.yml: backend has no `if: ${{ always() }}`")]
    [InlineData("backend does not need changes", "needs: [changes, unit, integration]", "needs: [unit, integration]", "ci.yml: backend does not need changes")]
    [InlineData("no step of backend reads changes' result", "${{ needs.changes.result }}", "success", "ci.yml: no step of backend reads needs.changes.result")]
    [InlineData("backend does not need a job gated on the scope", "needs: [changes, unit, integration]", "needs: [changes, unit]", "ci.yml: integration runs only when needs.changes.outputs.backend says so")]
    public void A_workflow_that_lets_backend_pass_without_its_scope_fails_the_rule(
        string variant,
        string piece,
        string replacement,
        string expected)
    {
        var workflow = Current.Replace(piece, replacement, StringComparison.Ordinal);
        workflow.ShouldNotBe(Current, $"{variant}: the variant changes nothing");

        var violation = Violations(workflow).ShouldHaveSingleItem(variant);

        violation.ShouldContain(expected, Case.Sensitive, variant);
    }

    /// <summary>
    /// The integration tests' own outputs gate their job (#784, #842): a failure of it must fail backend too, as one of
    /// a job gated on the backend output does.
    /// </summary>
    [Theory]
    [InlineData("integration")]
    [InlineData("integration-shards")]
    [InlineData("integration-selection")]
    [InlineData("integration-classes")]
    public void A_job_gated_on_an_integration_output_that_backend_does_not_need_fails_the_rule(string output)
    {
        var gated = Current.Replace(
            IntegrationGate,
            IntegrationGate.Replace("outputs.backend", $"outputs.{output}", StringComparison.Ordinal),
            StringComparison.Ordinal);
        gated.ShouldNotBe(Current);
        var unneeded = gated.Replace(
            "needs: [changes, unit, integration]",
            "needs: [changes, unit]",
            StringComparison.Ordinal);

        Violations(gated).ShouldBeEmpty();
        Violations(unneeded).ShouldHaveSingleItem().ShouldContain(
            $"ci.yml: integration runs only when needs.changes.outputs.{output} says so",
            Case.Sensitive);
    }

    /// <summary>
    /// backend passes only when each test job did what the change asked for: with integration classes selected, the job
    /// succeeded and had shards to run; without, it was skipped, and the scope itself holds nothing it should have run.
    /// </summary>
    [Theory]
    [InlineData(true, "full", "true", Learning, None, None, "success", "true", "[1,2,3]", "success")]
    [InlineData(true, "partial", "true", Learning, None, None, "success", "true", "[1]", "success")]
    [InlineData(true, "partial", "true", None, None, UnitReader, "success", "false", "[]", "skipped")]
    [InlineData(true, "none", "false", None, None, None, "skipped", "false", "[]", "skipped")]
    [InlineData(true, "partial", "false", Learning, None, None, "skipped", "false", "[]", "skipped")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "true", "[1]", "skipped")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "true", "[1]", "failure")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "true", "[]", "success")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "true", "", "success")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "false", "[]", "skipped")]
    [InlineData(false, "partial", "true", None, """["HostTests"]""", None, "success", "false", "[]", "skipped")]
    [InlineData(false, "partial", "true", None, None, IntegrationReader, "success", "false", "[]", "skipped")]
    [InlineData(false, "partial", "true", "", "", "", "success", "false", "[]", "skipped")]
    [InlineData(false, "full", "true", None, None, None, "success", "false", "[]", "skipped")]
    [InlineData(false, "partial", "true", None, None, UnitReader, "success", "false", "[]", "failure")]
    [InlineData(false, "partial", "true", Learning, None, None, "success", "", "", "skipped")]
    [InlineData(false, "partial", "true", Learning, None, None, "failure", "true", "[1]", "success")]
    [InlineData(false, "none", "false", None, None, None, "skipped", "true", "[1]", "skipped")]
    [InlineData(false, "none", "false", None, None, None, "skipped", "false", "[]", "cancelled")]
    public async Task Backend_passes_only_when_the_test_jobs_ran_what_the_change_needs(
        bool passes,
        string scope,
        string backend,
        string modules,
        string classes,
        string docTests,
        string unit,
        string integration,
        string shards,
        string integrationResult)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["needs.changes.result"] = "success",
            ["needs.changes.outputs.scope"] = scope,
            ["needs.changes.outputs.backend"] = backend,
            ["needs.changes.outputs.modules"] = modules,
            ["needs.changes.outputs.integration-classes"] = classes,
            ["needs.changes.outputs.doc-tests"] = docTests,
            ["needs.changes.outputs.integration"] = integration,
            ["needs.changes.outputs.integration-shards"] = shards,
            ["needs.unit.result"] = unit,
            ["needs.integration.result"] = integrationResult,
        };

        var (exitCode, output) = await StepOfBackendAsync("The scope was computed", values, []);

        (exitCode == 0).ShouldBe(passes, output);
    }

    /// <summary>
    /// A shard that never ran leaves no coverage report, whatever its job's result said, and backend names it.
    /// </summary>
    [Theory]
    [InlineData("[1]", 1)]
    [InlineData("[1,2]", 2)]
    [InlineData("[1,2]", 1)]
    [InlineData("[1]", 0)]
    public async Task Backend_fails_when_a_planned_shard_left_no_report(
        string shards,
        int reports)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["needs.changes.outputs.integration-shards"] = shards,
        };
        var files = Enumerable.Range(1, reports).Select(shard => $"coverage/Integration.Tests-{shard}.cobertura.xml");

        var (exitCode, output) = await StepOfBackendAsync("Every planned shard left its report", values, [.. files]);

        var planned = shards.Count(char.IsAsciiDigit);
        (exitCode == 0).ShouldBe(reports == planned, output);
        if (reports < planned)
        {
            output.ShouldContain($"shard {reports + 1} ", Case.Sensitive);
        }
    }

    /// <summary>
    /// Only a pull request against the default branch, not labelled ci:full, runs less than everything (#838). Checks
    /// belong to the head commit and CI does not run again when the base changes, so a pull request stacked on another
    /// one keeps its green backend when it is retargeted: it has to have earned it with a full run. A value GitHub
    /// leaves empty is no reason to run less.
    /// </summary>
    [Theory]
    [InlineData("pull_request", "false", "main", "main", "scope=partial of HEAD^1")]
    [InlineData("pull_request", "false", "trunk", "trunk", "scope=partial of HEAD^1")]
    [InlineData("pull_request", "false", "agent/12", "main", "scope=full")]
    [InlineData("pull_request", "false", "main", "trunk", "scope=full")]
    [InlineData("pull_request", "false", "", "main", "scope=full")]
    [InlineData("pull_request", "false", "main", "", "scope=full")]
    [InlineData("pull_request", "false", "", "", "scope=full")]
    [InlineData("pull_request", "true", "main", "main", "scope=full")]
    [InlineData("pull_request", "", "main", "main", "scope=full")]
    [InlineData("push", "", "", "main", "scope=full")]
    public async Task Only_a_pull_request_against_the_default_branch_runs_less_than_everything(
        string @event,
        string labelledFull,
        string baseBranch,
        string defaultBranch,
        string expected)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["github.event_name"] = @event,
            ["steps.labels.outputs.full"] = labelledFull,
            ["github.base_ref"] = baseBranch,
            ["github.event.repository.default_branch"] = defaultBranch,
        };

        var scope = await ScopeAsync(values);

        scope.ShouldBe(expected);
    }

    /// <summary>
    /// Runs the step of ci.yml's backend job whose name starts with <paramref name="name"/>, its env filled from
    /// <paramref name="values"/> by expression, in an empty directory that holds <paramref name="files"/>.
    /// </summary>
    private static async Task<(int ExitCode, string Output)> StepOfBackendAsync(
        string name,
        Dictionary<string, string> values,
        string[] files)
    {
        var (workflow, problem) = Workflows.Load("ci.yml");
        workflow.ShouldNotBeNull(problem);
        var backend = Workflows.Jobs(workflow).Single(job => job.Id == "backend").Job;
        var step = Workflows.Steps(backend).SingleOrDefault(candidate =>
            Workflows.Scalar(candidate, "name")?.StartsWith(name, StringComparison.Ordinal) == true);
        step.ShouldNotBeNull($"ci.yml's backend has no step named {name}");

        var directory = Directory.CreateTempSubdirectory("backend-").FullName;
        try
        {
            foreach (var file in files.Select(file => Path.Combine(directory, file)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, "<coverage />");
            }

            return await RunBashAsync(directory, Workflows.Scalar(step, "run")!, Filled(step, values));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A step's env with each expression replaced by its value.</summary>
    private static Dictionary<string, string> Filled(
        YamlNode step,
        Dictionary<string, string> values) =>
        Workflows.Env(step).ToDictionary(
            entry => entry.Name,
            entry => Expression().Replace(entry.Value, expression => values[expression.Groups["name"].Value]),
            StringComparer.Ordinal);

    /// <summary>
    /// What ci.yml's step <c>affected</c> writes to <c>$GITHUB_OUTPUT</c>, its env filled from
    /// <paramref name="values"/> by expression, run in <see cref="TwoCommits"/>.
    /// </summary>
    private static async Task<string> ScopeAsync(Dictionary<string, string> values)
    {
        var (workflow, problem) = Workflows.Load("ci.yml");
        workflow.ShouldNotBeNull(problem);
        var changes = Workflows.Jobs(workflow).Single(job => job.Id == "changes").Job;
        var step = Workflows.Steps(changes).Single(candidate => Workflows.Scalar(candidate, "id") == "affected");

        var sandbox = Directory.CreateTempSubdirectory("changes-").FullName;
        try
        {
            var repository = Directory.CreateDirectory(Path.Combine(sandbox, "repository")).FullName;
            var output = Path.Combine(sandbox, "output");
            var environment = Filled(step, values);
            environment["RUNNER_TEMP"] = sandbox;
            environment["GITHUB_OUTPUT"] = output;

            await BashAsync(repository, TwoCommits, environment);
            await BashAsync(repository, Workflows.Scalar(step, "run")!, environment);
            return (await File.ReadAllTextAsync(output)).Trim();
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }
    }

    private static async Task BashAsync(
        string directory,
        string script,
        Dictionary<string, string> environment)
    {
        var (exitCode, output) = await RunBashAsync(directory, script, environment);
        exitCode.ShouldBe(0, output);
    }

    /// <summary>Runs a script as a step with <c>shell: bash</c> runs, without the developer's git configuration.</summary>
    private static async Task<(int ExitCode, string Output)> RunBashAsync(
        string directory,
        string script,
        Dictionary<string, string> environment)
    {
        var start = new ProcessStartInfo("bash", ["--noprofile", "--norc", "-eo", "pipefail", "-c", script])
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var inherited = start.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.Ordinal)).ToList();
        foreach (var name in inherited)
        {
            start.Environment.Remove(name);
        }

        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("bash did not start.");
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return (process.ExitCode, $"{await output}{await error}");
    }

    /// <summary>An expression in a step's env, <c>${{ name }}</c>.</summary>
    [GeneratedRegex(@"\$\{\{\s*(?<name>[^}\s]+)\s*\}\}")]
    private static partial Regex Expression();

    private static List<string> Violations(string workflow)
    {
        using var reader = new StringReader(workflow);
        var stream = new YamlStream();
        stream.Load(reader);
        return [.. BackendFailsWithoutAScope.Violations((YamlMappingNode)stream.Documents[0].RootNode)];
    }
}
