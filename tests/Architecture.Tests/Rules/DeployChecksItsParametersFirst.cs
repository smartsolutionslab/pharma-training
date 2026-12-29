namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A secret or variable the GitHub environment lacks reaches a deploy job as an empty <c>Parameters__*</c>, and
/// <c>aspire deploy</c> would fail on it minutes in, or deploy a broken realm (#451). So each deploying job's
/// <c>aspire deploy</c> step runs <see cref="Check"/> first, in the same step, where the step's own <c>Parameters__*</c>
/// are set: it names every empty one and refuses a malformed Keycloak client secret. The check lives in one script, tested
/// with the rest (<c>DeployParametersCheckTests</c>), never as a copy inline in each job.
/// </summary>
public sealed class DeployChecksItsParametersFirst : IArchitectureRule
{
    private const string Check = "bash .github/scripts/check-deploy-parameters.sh --in-job";

    private const string Deploy = "aspire\" deploy";

    public string Description => "Each deploy job's aspire deploy step runs check-deploy-parameters.sh --in-job before it deploys.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of("deploy.yml");

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/deploy.yml",
        """
        jobs:
          planted:
            environment: staging
            steps:
              - run: '"$HOME/.aspire/bin/aspire" deploy -e staging'
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (deploy, problem) = Workflows.Load(model, "deploy.yml");
        if (deploy is null) return [problem!];

        List<string> violations = [];
        var jobs = Workflows.Jobs(deploy).Where(job => Workflows.Scalar(job.Job, "environment") is not null);
        foreach (var (id, job) in jobs)
        {
            var run = Workflows.Steps(job)
                .Select(step => Workflows.Scalar(step, "run"))
                .FirstOrDefault(script => script?.Contains(Deploy, StringComparison.Ordinal) == true);
            if (run is null)
            {
                violations.Add($"deploy.yml job '{id}' has no step that runs aspire deploy.");
                continue;
            }

            var check = run.IndexOf(Check, StringComparison.Ordinal);
            if (check < 0 || check > run.IndexOf(Deploy, StringComparison.Ordinal))
            {
                violations.Add($"deploy.yml job '{id}' does not run `{Check}` before aspire deploy, in the same step.");
            }

            if (run.Contains("is empty; set the environment", StringComparison.Ordinal))
            {
                violations.Add($"deploy.yml job '{id}' checks its parameters inline; the check is {Check}'s.");
            }
        }

        return violations;
    }
}
