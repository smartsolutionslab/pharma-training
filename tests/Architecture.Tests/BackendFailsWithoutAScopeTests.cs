using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// <see cref="BackendFailsWithoutAScope"/> on workflows written here, each a variant of ci.yml's shape (#782,
/// docs/adr/0066): changes runs affected.sh, unit and integration run only on its backend output, and backend needs all
/// three, runs always() and fails in its first step unless changes succeeded.
/// </summary>
public class BackendFailsWithoutAScopeTests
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

    private static List<string> Violations(string workflow)
    {
        using var reader = new StringReader(workflow);
        var stream = new YamlStream();
        stream.Load(reader);
        return [.. BackendFailsWithoutAScope.Violations((YamlMappingNode)stream.Documents[0].RootNode)];
    }
}
