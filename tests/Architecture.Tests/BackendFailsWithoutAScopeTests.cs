using System.Diagnostics;
using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// <see cref="BackendFailsWithoutAScope"/> on workflows written here, each a variant of ci.yml's shape (#782,
/// docs/adr/0066): changes runs affected.sh, unit and integration run only on its backend output, and backend needs all
/// three, runs always() and fails in its first step unless changes succeeded. And ci.yml's own step that computes the
/// scope, run as the runner runs it: when it narrows a run, and when everything runs.
/// </summary>
public partial class BackendFailsWithoutAScopeTests
{
    /// <summary>backend's step that reads changes' result; a variant gives it an <c>if:</c>.</summary>
    private const string ScopeStep = "      - name: The scope was computed";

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
            var environment = Workflows.Env(step).ToDictionary(
                entry => entry.Name,
                entry => Expression().Replace(entry.Value, expression => values[expression.Groups["name"].Value]),
                StringComparer.Ordinal);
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

    /// <summary>Runs a script as a step with <c>shell: bash</c> runs, without the developer's git configuration.</summary>
    private static async Task BashAsync(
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
        process.ExitCode.ShouldBe(0, $"{await output}{await error}");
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
