using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The README's one-time setup (#129) is what lets the deploy run: it registers the subscription's resource providers, which
/// the deploying identity, Contributor on the resource group alone, cannot register itself, and it lets that identity assign
/// only the roles a condition lists, so it cannot make itself or anyone else Owner. A provider or a role the published Bicep
/// needs and the README leaves out fails the deploy in Azure (MissingSubscriptionRegistration, AuthorizationFailed), which
/// no other test sees (#532).
/// </summary>
[Trait("Module", "All")]
public partial class AppHostDeployPermissionsTests
{
    /// <summary>Providers every subscription has registered, which the setup need not name.</summary>
    private static readonly HashSet<string> RegisteredByDefault = [with(StringComparer.OrdinalIgnoreCase), "Microsoft.Authorization", "Microsoft.Resources"];

    private static readonly string RepositoryRoot = Path.GetFullPath(Path.Combine(
        Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath,
        "..",
        ".."));

    public static TheoryData<string> EveryDeployment { get; } = [PublishedAppHost.Staging, PublishedAppHost.Production];

    [Theory]
    [MemberData(nameof(EveryDeployment))]
    public async Task The_deploying_identity_may_assign_every_role_the_deploy_assigns(string environment)
    {
        var bicep = await PublishedAppHost.PublishAsync(environment, TestContext.Current.CancellationToken);
        var readme = await File.ReadAllTextAsync(
            Path.Combine(RepositoryRoot, "README.md"),
            TestContext.Current.CancellationToken);
        var allowed = AllowedRolesPattern().Match(readme);
        allowed.Success.ShouldBeTrue("The README's one-time setup no longer lists the roles the deploying identity may assign (roles='…').");
        var listed = allowed.Groups["roles"].Value.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var assigned = bicep.Files.Values.SelectMany(text => AssignedRolePattern().Matches(text).Select(match => match.Groups["role"].Value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        assigned.ShouldNotBeEmpty();
        assigned.Where(role => !listed.Contains(role)).ShouldBeEmpty($"The {environment} deploy assigns these roles, which the README's condition does not let the deploying identity assign.");
    }

    [Theory]
    [MemberData(nameof(EveryDeployment))]
    public async Task The_setup_registers_every_resource_provider_the_deploy_uses(string environment)
    {
        var bicep = await PublishedAppHost.PublishAsync(environment, TestContext.Current.CancellationToken);
        var readme = await File.ReadAllTextAsync(
            Path.Combine(RepositoryRoot, "README.md"),
            TestContext.Current.CancellationToken);
        var providers = ProvidersPattern().Match(readme);
        providers.Success.ShouldBeTrue("The README's one-time setup no longer lists the resource providers it registers.");
        var registered = ProviderNamePattern().Matches(providers.Value).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var used = bicep.Files.Values.SelectMany(text => ResourceTypePattern().Matches(text).Select(match => match.Groups["provider"].Value))
            .Where(provider => !RegisteredByDefault.Contains(provider))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        used.ShouldNotBeEmpty();
        used.Where(provider => !registered.Contains(provider)).ShouldBeEmpty($"The {environment} deploy creates resources of these providers, which the README's setup does not register.");
    }

    [GeneratedRegex(@"roles='(?<roles>[^']*)'")]
    private static partial Regex AllowedRolesPattern();

    [GeneratedRegex(@"roleDefinitions', '(?<role>[0-9a-fA-F-]{36})'")]
    private static partial Regex AssignedRolePattern();

    [GeneratedRegex(@"\*\*Resource providers\*\*[^\n]*")]
    private static partial Regex ProvidersPattern();

    [GeneratedRegex(@"Microsoft\.[A-Za-z]+")]
    private static partial Regex ProviderNamePattern();

    [GeneratedRegex(@"^resource \w+ '(?<provider>Microsoft\.[A-Za-z]+)/", RegexOptions.Multiline)]
    private static partial Regex ResourceTypePattern();
}
