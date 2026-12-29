using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A resource provider the subscription has not registered fails a deploy only when Azure first creates a resource of it,
/// minutes in, after the images were pushed and some apps redeployed: run 46933058551 failed at <c>provision-messaging</c>
/// with <c>MissingSubscriptionRegistration</c> for <c>Microsoft.ServiceBus</c> and left the services on their previous
/// revision (#576). So each deploy job runs <see cref="Script"/> after it signs in and before it deploys, which fails at
/// once naming every provider that is not registered; the script lists exactly the providers of the README's one-time
/// setup, and every <c>az provider register</c> in the README waits until the provider is registered.
/// </summary>
public sealed partial class DeployChecksTheResourceProvidersFirst : IArchitectureRule
{
    private const string Script = ".github/scripts/check-resource-providers.sh";

    public string Description => "Each deploy job checks the README's resource providers are registered, after azure/login and before it deploys.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of("deploy.yml");

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/deploy.yml",
        """
        jobs:
          planted:
            environment: staging
            steps:
              - uses: azure/login@v2
              - run: '"$HOME/.aspire/bin/aspire" deploy -e staging'
        """).With(
        "README.md",
        """
        1. **Resource providers**: `az provider register --wait --namespace Microsoft.App`
        """).With(
        ".github/scripts/check-resource-providers.sh",
        """
        Microsoft.App/managedEnvironments@2024-03-01
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (deploy, problem) = Workflows.Load(model, "deploy.yml");
        if (deploy is null) return [problem!];

        List<string> violations = [];
        foreach (var (id, job) in Workflows.Jobs(deploy).Where(job => Workflows.Scalar(
            job.Job,
            "environment") is not null))
        {
            var steps = Workflows.Steps(job).ToList();
            var login = steps.FindIndex(step => Workflows.Scalar(
                step,
                "uses")?.StartsWith("azure/login@", StringComparison.Ordinal) == true);
            var check = steps.FindIndex(step => Workflows.Scalar(
                step,
                "run")?.Contains($"bash {Script}", StringComparison.Ordinal) == true);
            var deploys = steps.FindIndex(step => Workflows.Scalar(
                step,
                "run")?.Contains("aspire\" deploy", StringComparison.Ordinal) == true);
            if (check < 0 || login < 0 || deploys < 0 || check < login || check > deploys)
            {
                violations.Add($"deploy.yml job '{id}' does not run `bash {Script}` after azure/login and before its aspire deploy step.");
            }
        }

        var root = model.Root;
        var scriptPath = Path.Combine(root, Script);
        var readme = File.ReadAllLines(Path.Combine(root, "README.md"));
        var setup = readme.FirstOrDefault(line => line.StartsWith(
            "1. **Resource providers**",
            StringComparison.Ordinal));
        if (setup is null)
        {
            violations.Add("README.md has no one-time setup step '1. **Resource providers**' listing the providers to register.");
        }
        else if (!File.Exists(scriptPath))
        {
            violations.Add($"{Script} does not exist.");
        }
        else
        {
            var listed = Providers().Matches(setup).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
            var checkedProviders = File.ReadAllLines(scriptPath)
                .Select(line => line.Trim())
                .Select(line => ProviderLine().Match(line))
                .Where(match => match.Success)
                .Select(match => match.Groups["provider"].Value)
                .ToHashSet(StringComparer.Ordinal);
            violations.AddRange(listed.Except(checkedProviders, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(provider => $"{Script} does not check {provider}, which the README's one-time setup registers."));
            violations.AddRange(checkedProviders.Except(listed, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(provider => $"{Script} checks {provider}, which the README's one-time setup does not register."));
        }

        violations.AddRange(readme
            .Select((line, index) => (line, number: index + 1))
            .Where(entry => entry.line.Contains(
                "az provider register",
                StringComparison.Ordinal) && !Register().Matches(entry.line).All(match => match.Value.Contains(
                    "--wait",
                    StringComparison.Ordinal)))
            .Select(entry => $"README.md:{entry.number}: runs `az provider register` without --wait; the deploy checks the provider is registered, which takes minutes."));

        return violations;
    }

    [GeneratedRegex(@"Microsoft\.[A-Za-z]+")]
    private static partial Regex Providers();

    [GeneratedRegex(@"^(?<provider>Microsoft\.[A-Za-z]+)/[A-Za-z]+@[0-9]{4}-[0-9]{2}-[0-9]{2}(?:-preview)?$")]
    private static partial Regex ProviderLine();

    [GeneratedRegex(@"az provider register[^`]*")]
    private static partial Regex Register();
}
