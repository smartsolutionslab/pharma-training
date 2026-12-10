using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A pull request's CI runs only what its change affects (#782, docs/adr/0066): a job of <c>ci.yml</c> runs
/// <c>.github/scripts/affected.sh</c>, and the backend's test jobs run only when its <c>backend</c> output is true.
/// <c>backend</c> is the check the board and the review step watch, and a job whose need failed is skipped, which a
/// required check counts as passed. So <c>backend</c> needs the job that computes the scope, runs <c>always()</c>, and
/// has a step that reads that job's result, so it fails when the scope could not be computed. That step has no
/// <c>if:</c>, or one that contains <c>always()</c>: under any other condition, which a failed or skipped scope job can
/// make false, the step is skipped and <c>backend</c> passes. And <c>backend</c> needs every job the scope's
/// <c>backend</c> output gates, so a failure of one fails it too. Jobs gated on <c>web</c> are not this rule's:
/// <c>frontend</c> is the generated workflow's, and follows it (#786).
/// </summary>
public sealed partial class BackendFailsWithoutAScope : IArchitectureRule
{
    private const string Workflow = "ci.yml";

    private const string Script = ".github/scripts/affected.sh";

    private const string Backend = "backend";

    public string Description => "ci.yml's backend job needs the job that runs affected.sh, runs always(), fails in an ungated step unless that job succeeded, and needs every job gated on its backend output.";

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
        var always = Workflows.Scalar(backend, "if")?.Contains("always()", StringComparison.Ordinal) == true;
        if (!always)
        {
            violations.Add($"{Workflow}: {Backend} has no `if: ${{{{ always() }}}}`, so a failed {scope} skips it, and a skipped required check counts as passed.");
        }

        var checks = Workflows.Steps(backend).Where(step => ReadsResultOf(step, scope)).ToList();
        if (checks.Count == 0)
        {
            violations.Add($"{Workflow}: no step of {Backend} reads needs.{scope}.result, so {Backend} passes when the scope could not be computed. Give it a first step that fails unless needs.{scope}.result is success.");
        }
        else if (!checks.Any(HasNoGate))
        {
            violations.Add($"{Workflow}: {Backend}'s step that reads needs.{scope}.result runs only if: {Workflows.Scalar(checks[0], "if")}, so a run whose scope could not be computed can skip it and pass {Backend}. Give that step no if:, or one that contains always().");
        }

        foreach (var (id, job) in jobs.Where(candidate => candidate.Id != Backend && !needs.Contains(candidate.Id)))
        {
            var gates = Workflows.Scalar(job, "if") is { } gate
                && BackendOutput().Matches(gate).Any(output => scopeJobs.Contains(output.Groups["job"].Value));
            if (gates)
            {
                violations.Add($"{Workflow}: {id} runs only when needs.{scope}.outputs.backend says so, but {Backend} does not need it, so a failed {id} passes {Backend}. Add {id} to {Backend}'s needs.");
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

    /// <summary>
    /// Whether the step has no <c>if:</c>, or one that contains <c>always()</c>: then only a step before it that
    /// failed, which fails the job anyway, keeps it from running.
    /// </summary>
    private static bool HasNoGate(YamlNode step) =>
        Workflows.Value(step, "if") is null
        || Workflows.Scalar(step, "if")?.Contains("always()", StringComparison.Ordinal) == true;

    /// <summary>A job's <c>needs</c>, given as one name or a list.</summary>
    private static HashSet<string> Needs(YamlNode job) => Workflows.Value(job, "needs") switch
    {
        YamlScalarNode { Value: { } one } => [with(StringComparer.Ordinal), one],
        YamlSequenceNode many => [with(StringComparer.Ordinal), .. many.Children.OfType<YamlScalarNode>().Select(need => need.Value ?? string.Empty)],
        _ => [with(StringComparer.Ordinal)],
    };

    /// <summary><c>needs.&lt;job&gt;.outputs.backend</c>, and not an output whose name only starts with it.</summary>
    [GeneratedRegex(@"\bneeds\.(?<job>[A-Za-z0-9_-]+)\.outputs\.backend(?![A-Za-z0-9_-])")]
    private static partial Regex BackendOutput();
}
