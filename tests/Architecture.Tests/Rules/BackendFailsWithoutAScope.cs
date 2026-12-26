using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A pull request's CI runs only what its change affects (#782, docs/adr/0066): a job of <c>ci.yml</c> runs
/// <c>.github/scripts/affected.sh</c>, and the backend's test jobs run only when its <c>backend</c> output is true,
/// <c>integration</c> only when its <c>integration</c> output is (#784). Every output named <c>integration-…</c> says
/// what of the integration tests runs, so a job gated on one counts the same (#842).
/// <c>backend</c> is the check the board and the review step watch, and a job whose need failed is skipped, which a
/// required check counts as passed. So <c>backend</c> needs the job that computes the scope, runs under exactly
/// <c>always()</c>, and has a step that reads that job's result, so it fails when the scope could not be computed.
/// That step has no
/// <c>if:</c> or exactly <c>always()</c>, and no <c>continue-on-error</c> but false: under any other condition, which a
/// failed or skipped scope job can make false (<c>always() &amp;&amp; …</c> included), the step may be skipped, and a
/// step that continues on error cannot fail; either way <c>backend</c> passes. And <c>backend</c> needs every job the
/// scope's <c>backend</c> or integration outputs gate, so a failure of one fails it too. Jobs gated on <c>web</c> are
/// not this rule's: <c>frontend</c> is the generated workflow's, and follows it (#786).
/// </summary>
public sealed partial class BackendFailsWithoutAScope : IArchitectureRule
{
    private const string Workflow = "ci.yml";

    private const string Script = ".github/scripts/affected.sh";

    private const string Backend = "backend";

    public string Description => "ci.yml's backend job needs the job that runs affected.sh, runs under always() alone, fails unless that job succeeded in a step with no if: but always() and no continue-on-error, and needs every job gated on its backend output or an integration one.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (workflow, problem) = Workflows.Load(Workflow);
        if (workflow is null) return [problem!];

        return Violations(workflow);
    }

    /// <summary>The violations in a workflow read as YAML, named as <see cref="Workflow"/>.</summary>
    public static IEnumerable<string> Violations(YamlMappingNode workflow)
    {
        Ensure.That(workflow).IsNotNull();

        var jobs = Workflows.Jobs(workflow).ToList();
        var scopeJobs = jobs.Where(job => RunsTheScript(job.Job)).Select(job => job.Id).ToList();
        if (scopeJobs.Count == 0)
        {
            return [$"{Workflow}: no job runs {Script}, so no run knows what its change affects. Add a job that runs it, and make {Backend} need it (docs/adr/0066)."];
        }

        var backend = jobs.Where(job => job.Id == Backend).Select(job => job.Job).FirstOrDefault();
        if (backend is null) return [$"{Workflow}: has no {Backend} job, the check the board watches."];

        var needs = Needs(backend);
        var scope = scopeJobs.FirstOrDefault(needs.Contains);
        if (scope is null)
        {
            return [$"{Workflow}: {Backend} does not need {string.Join(" or ", scopeJobs)}, the job that runs {Script}, so a run whose scope could not be computed passes {Backend}."];
        }

        List<string> violations = [];
        if (!IsAlways(Workflows.Scalar(backend, "if")))
        {
            violations.Add($"{Workflow}: {Backend} has no `if: ${{{{ always() }}}}`, so a failed {scope} skips it, and a skipped required check counts as passed.");
        }

        var checks = Workflows.Steps(backend)
            .Select((step, index) => (Step: step, Name: StepName(step, index)))
            .Where(check => ReadsResultOf(check.Step, scope))
            .ToList();
        if (checks.Count == 0)
        {
            violations.Add($"{Workflow}: no step of {Backend} reads needs.{scope}.result, so {Backend} passes when the scope could not be computed. Give it a first step that fails unless needs.{scope}.result is success.");
        }
        else if (checks.All(check => WhatLetsItPass(check.Step).Count > 0))
        {
            violations.AddRange(checks.Select(check => $"{Workflow}: {Backend}'s step \"{check.Name}\" reads needs.{scope}.result but {string.Join(" and ", WhatLetsItPass(check.Step))}, so a run whose scope could not be computed can pass {Backend}. Give that step no if: or exactly `if: always()`, and no continue-on-error but false."));
        }

        foreach (var (id, job) in jobs.Where(candidate => candidate.Id != Backend && !needs.Contains(candidate.Id)))
        {
            var gate = Workflows.Scalar(job, "if") ?? string.Empty;
            var output = TestJobsOutput().Matches(gate).FirstOrDefault(match => scopeJobs.Contains(match.Groups["job"].Value));
            if (output is not null)
            {
                violations.Add($"{Workflow}: {id} runs only when {output.Value} says so, but {Backend} does not need it, so a failed {id} passes {Backend}. Add {id} to {Backend}'s needs.");
            }
        }

        return violations;
    }

    /// <summary>Whether a step of the job runs <see cref="Script"/>.</summary>
    private static bool RunsTheScript(YamlNode job) =>
        Workflows.Steps(job).Select(step => Workflows.Scalar(step, "run")).Any(run => run?.Contains(
            Script,
            StringComparison.Ordinal) == true);

    /// <summary>Whether the step reads <c>needs.&lt;need&gt;.result</c>, in its env or its run.</summary>
    private static bool ReadsResultOf(
        YamlNode step,
        string need)
    {
        var result = $"needs.{need}.result";
        return Workflows.Scalar(step, "run")?.Contains(result, StringComparison.Ordinal) == true
            || Workflows.Env(step).Any(entry => entry.Value.Contains(result, StringComparison.Ordinal));
    }

    /// <summary>A step by its name, else its id, else its place among the job's steps.</summary>
    private static string StepName(
        YamlNode step,
        int index) => Workflows.Scalar(step, "name") ?? Workflows.Scalar(step, "id") ?? $"number {index + 1}";

    /// <summary>
    /// What lets the step pass while the scope job failed or was skipped: an <c>if:</c> other than <c>always()</c>
    /// alone, which may skip it, or a <c>continue-on-error</c> other than false, which keeps its failure from failing
    /// the job. With neither, only a step before it that failed, which fails the job anyway, keeps it from running.
    /// </summary>
    private static List<string> WhatLetsItPass(YamlNode step)
    {
        List<string> reasons = [];
        var gate = Workflows.Scalar(step, "if");
        if (Workflows.Value(step, "if") is not null && !IsAlways(gate))
        {
            reasons.Add($"runs only if: {gate}");
        }

        var continueOnError = Workflows.Scalar(step, "continue-on-error");
        if (Workflows.Value(step, "continue-on-error") is not null && continueOnError != "false")
        {
            reasons.Add($"has continue-on-error: {continueOnError}");
        }

        return reasons;
    }

    /// <summary>Whether the condition is <c>always()</c> alone, with or without <c>${{ }}</c> around it.</summary>
    private static bool IsAlways(string? condition)
    {
        var expression = condition?.Trim() ?? string.Empty;
        var wrapped = expression.StartsWith("${{", StringComparison.Ordinal);
        if (wrapped && expression.EndsWith("}}", StringComparison.Ordinal))
        {
            expression = expression[3..^2].Trim();
        }

        return expression == "always()";
    }

    /// <summary>A job's <c>needs</c>, given as one name or a list.</summary>
    private static HashSet<string> Needs(YamlNode job) => Workflows.Value(job, "needs") switch
    {
        YamlScalarNode { Value: { } one } => [with(StringComparer.Ordinal), one],
        YamlSequenceNode many => [with(StringComparer.Ordinal), .. many.Children.OfType<YamlScalarNode>().Select(need => need.Value ?? string.Empty)],
        _ => [with(StringComparer.Ordinal)],
    };

    /// <summary><c>needs.&lt;job&gt;.outputs.backend</c>, <c>.integration</c> or an <c>.integration-…</c> one, and not an output whose name only starts so.</summary>
    [GeneratedRegex(@"\bneeds\.(?<job>[A-Za-z0-9_-]+)\.outputs\.(backend|integration(-[A-Za-z0-9_-]+)?)(?![A-Za-z0-9_-])")]
    private static partial Regex TestJobsOutput();
}
