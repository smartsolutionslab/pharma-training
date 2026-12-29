using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// The staging runs, the end-to-end run (<c>x1-staging.yml</c>, #130) and the demo seed (<c>demo-seed-staging.yml</c>,
/// #457), read their secrets from the <c>staging</c> environment their own job names. GitHub gives a job an environment's
/// secrets only in a run of its own: called from <c>deploy.yml</c> (<c>workflow_call</c>) the job got the environment's
/// variables but none of its secrets (docs/adr/0049). So each starts by hand or on its own once a <c>deploy</c> run on
/// <c>main</c> completes (<c>workflow_run</c>), and its jobs run only when that run succeeded. Each checks out the commit
/// that run deployed, not whatever <c>main</c> holds by then. No workflow calls either one, so none hands it secrets, and
/// never <c>secrets: inherit</c>, which would hand it every secret the deploy holds (#442).
/// </summary>
public sealed class StagingRunsStartOnTheirOwnAfterTheDeploy : IArchitectureRule
{
    private const string Condition = "github.event_name == 'workflow_dispatch' || github.event.workflow_run.conclusion == 'success'";

    private const string DeployedCommit = "${{ github.event.workflow_run.head_sha || github.sha }}";

    private static readonly string[] Runs = ["x1-staging.yml", "demo-seed-staging.yml"];

    private static readonly string[] Triggers = ["workflow_dispatch", "workflow_run"];

    public string Description => $"{string.Join(" and ", Runs)} start by hand or after a successful deploy on main, on their own, check out the deployed commit and read their secrets from staging.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of(["deploy.yml", .. Runs]);

    /// <summary>The job runs after a deploy that failed, too.</summary>
    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/x1-staging.yml",
        """
        on:
          workflow_dispatch:
          workflow_run: { workflows: [deploy], types: [completed], branches: [main] }
        jobs:
          planted:
            environment: staging
        """).With(
        ".github/workflows/deploy.yml",
        """
        name: deploy
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (deploy, deployProblem) = Workflows.Load(model, "deploy.yml");
        if (deploy is null) return [deployProblem!];

        var deployName = Workflows.Scalar(deploy, "name") ?? "deploy.yml";
        List<string> violations = [];
        foreach (var name in Runs)
        {
            var (run, runProblem) = Workflows.Load(model, name);
            if (run is null)
            {
                violations.Add(runProblem!);
                continue;
            }

            violations.AddRange(TriggerChecks(name, run, deployName));
            violations.AddRange(JobChecks(name, run));
            violations.AddRange(Callers(model, name));
        }

        return violations;
    }

    private static IEnumerable<string> TriggerChecks(
        string name,
        YamlMappingNode run,
        string deployName)
    {
        var on = Workflows.Value(run, "on");
        var triggers = on is YamlMappingNode mapping
            ? mapping.Children.Keys.OfType<YamlScalarNode>().Select(trigger => trigger.Value ?? string.Empty).Order(StringComparer.Ordinal).ToList()
            : [];
        if (!triggers.SequenceEqual(Triggers, StringComparer.Ordinal))
        {
            yield return $"{name} runs on [{string.Join(", ", triggers)}]; it starts by hand (workflow_dispatch) or on its own after the deploy (workflow_run) alone.";
        }

        var after = Workflows.Value(on, "workflow_run");
        if (!List(Workflows.Value(after, "workflows")).SequenceEqual([deployName], StringComparer.Ordinal))
        {
            yield return $"{name}'s workflow_run does not follow the workflow '{deployName}' alone.";
        }

        if (!List(Workflows.Value(after, "types")).SequenceEqual(["completed"], StringComparer.Ordinal))
        {
            yield return $"{name}'s workflow_run does not start when the deploy has completed (types: [completed]).";
        }

        if (!List(Workflows.Value(after, "branches")).SequenceEqual(["main"], StringComparer.Ordinal))
        {
            yield return $"{name}'s workflow_run does not follow deploys on main alone (branches: [main]).";
        }
    }

    private static IEnumerable<string> JobChecks(
        string name,
        YamlMappingNode run)
    {
        foreach (var (id, job) in Workflows.Jobs(run))
        {
            if (Workflows.Scalar(job, "environment") != "staging")
            {
                yield return $"{name} job '{id}' does not name the environment staging, whose secrets it reads.";
            }

            var condition = Workflows.Scalar(job, "if")?.Replace(
                "${{",
                string.Empty,
                StringComparison.Ordinal).Replace("}}", string.Empty, StringComparison.Ordinal).Trim();
            if (condition != Condition)
            {
                yield return $"{name} job '{id}' does not run only by hand or after a successful deploy (if: {Condition}).";
            }

            foreach (var step in Workflows.Steps(job).Where(step => Workflows.Scalar(step, "uses")?.StartsWith(
                "actions/checkout@",
                StringComparison.Ordinal) == true))
            {
                if (Workflows.Scalar(Workflows.Value(step, "with"), "ref") != DeployedCommit)
                {
                    yield return $"{name}:{step.Start.Line}: job '{id}' does not check out the deployed commit (ref: {DeployedCommit}).";
                }
            }
        }
    }

    private static IEnumerable<string> Callers(
        ArchitectureModel model,
        string name)
    {
        foreach (var workflow in Workflows.Names(model))
        {
            var (root, _) = Workflows.Load(model, workflow);
            if (root is null) continue;

            foreach (var (id, _) in Workflows.Jobs(root).Where(job => (Workflows.Scalar(
                job.Job,
                "uses") ?? string.Empty).EndsWith(name, StringComparison.Ordinal)))
            {
                yield return $"{workflow} job '{id}' calls {name}; called, its job gets none of staging's secrets, so it runs on its own after the deploy.";
            }
        }
    }

    private static List<string> List(YamlNode? node) => node switch
    {
        YamlSequenceNode sequence => [.. sequence.Children.OfType<YamlScalarNode>().Select(item => item.Value ?? string.Empty)],
        YamlScalarNode { Value: { } value } => [value],
        _ => [],
    };
}
