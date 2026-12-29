using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// No workflow reads every secret at once (<c>toJSON(secrets)</c>): a step holding them all prints them all with one
/// careless line, and GitHub takes a workflow that does for a malicious one and holds every run until someone approves
/// it. A step reads the secrets it needs by name; each service's broker password is derived from one key,
/// <c>MESSAGING_SERVICES_KEY</c>, as each database role's is from <c>DATABASE_ROLES_KEY</c> (docs/adr/0011, D3).
/// </summary>
public sealed partial class WorkflowsNeverReadEverySecret : IArchitectureRule
{
    public string Description => "No workflow reads toJSON(secrets); a step reads the secrets it needs by name.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.All;

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/planted.yml",
        """
        on: push
        jobs:
          print:
            steps:
              - run: echo "$SECRETS"
                env:
                  SECRETS: ${{ toJSON(secrets) }}
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        foreach (var name in Workflows.Names(model))
        {
            var (workflow, _) = Workflows.Load(model, name);
            if (workflow is null) continue;

            foreach (var scalar in workflow.AllNodes.OfType<YamlScalarNode>().Where(scalar => EverySecret().IsMatch(scalar.Value ?? string.Empty)))
            {
                yield return $"{name}:{scalar.Start.Line}: reads every secret (toJSON(secrets)); read the secrets the step needs by name.";
            }
        }
    }

    [GeneratedRegex(@"toJSON\(\s*secrets\s*\)", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex EverySecret();
}
