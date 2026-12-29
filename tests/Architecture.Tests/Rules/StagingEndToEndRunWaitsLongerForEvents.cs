using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// The end-to-end run against staging (<c>x1-staging.yml</c>) starts within seconds of a deploy, while staging's new
/// revisions settle. Its steps that wait for a module to learn of something from an integration event wait 30 seconds
/// locally and in CI, which twice ran out on staging straight after a deploy although a run minutes later passed (#650).
/// So the step that runs Playwright sets <c>E2E_EVENT_WAIT_SECONDS</c> to a whole number above 30, at most 600 (what
/// <c>e2e/eventWait.ts</c> accepts), and no other workflow sets it: locally and in CI the wait stays as it is.
/// </summary>
public sealed class StagingEndToEndRunWaitsLongerForEvents : IArchitectureRule
{
    private const string EndToEnd = "x1-staging.yml";

    private const string Variable = "E2E_EVENT_WAIT_SECONDS";

    private const int Default = 30;

    private const int Longest = 600;

    public string Description =>
        $"{EndToEnd}'s Playwright step sets {Variable} above {Default} and at most {Longest}, and no other workflow sets it.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of(EndToEnd);

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/x1-staging.yml",
        """
        jobs:
          end-to-end:
            steps:
              - run: pnpm exec playwright test
                env:
                  E2E_EVENT_WAIT_SECONDS: planted
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        List<string> violations = [];
        foreach (var name in Workflows.Names(model))
        {
            var (workflow, problem) = Workflows.Load(model, name);
            if (workflow is null)
            {
                violations.Add(problem!);
                continue;
            }

            var jobs = Workflows.Jobs(workflow).ToList();
            var steps = jobs.SelectMany(job => Workflows.Steps(job.Job)).ToList();
            var settings = Workflows.Env(workflow)
                .Concat(jobs.SelectMany(job => Workflows.Env(job.Job)))
                .Concat(steps.SelectMany(Workflows.Env))
                .Where(entry => entry.Name == Variable)
                .ToList();

            if (name != EndToEnd)
            {
                violations.AddRange(settings.Select(_ =>
                    $"{name} sets {Variable}; only {EndToEnd} waits longer for events, locally and in CI the wait stays {Default} s."));
                continue;
            }

            var playwright = steps
                .Where(step => (Workflows.Scalar(step, "run") ?? string.Empty).Contains(
                    "playwright test",
                    StringComparison.Ordinal))
                .ToList();
            if (playwright.Count == 0)
            {
                violations.Add($"{name} runs no Playwright test; this rule no longer guards it.");
                continue;
            }

            foreach (var step in playwright)
            {
                var value = Workflows.Env(step).Where(entry => entry.Name == Variable).Select(entry => entry.Value).FirstOrDefault();
                if (value is null)
                {
                    violations.Add($"{name}'s Playwright step does not set {Variable}; straight after a deploy {Default} s is too short for events on staging (#650).");
                }
                else if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var seconds) || seconds <= Default || seconds > Longest)
                {
                    violations.Add($"{name}'s Playwright step sets {Variable} to '{value}'; it must be a whole number of seconds above {Default}, at most {Longest}.");
                }
            }
        }

        return violations;
    }
}
