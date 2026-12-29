using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// No two modules register a policy under the same name, whether or not an endpoint or a tool names it: the host has
/// one policy table, so one registration would silently replace the other. The host refuses to start on exactly these
/// names, because both ask <see cref="ModulePolicyOwners"/>, registering the modules in the order the host does.
/// </summary>
public sealed class EveryPolicyIsRegisteredByOneModule : IArchitectureRule
{
    private const string ApiSuffix = ".Api";

    public string Description => "Every policy name is registered by one module's IModulePolicies, and by no other module.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model, "Api");

    public RuleProbe Probe => RuleProbe
        .Planting(
            "src/Modules/Planted/Planted.Api/PlantedPolicies.cs",
            """
            using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
            using Microsoft.AspNetCore.Authorization;

            namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Api;

            public sealed class PlantedPolicies : IModulePolicies
            {
                public void AddPolicies(AuthorizationBuilder policies) =>
                    policies.AddPolicy("planted.read", policy => policy.RequireAuthenticatedUser());
            }
            """)
        .With(
            "src/Modules/Other/Other.Api/OtherPolicies.cs",
            """
            using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
            using Microsoft.AspNetCore.Authorization;

            namespace SmartSolutionsLab.PharmaTraining.Modules.Other.Api;

            public sealed class OtherPolicies : IModulePolicies
            {
                public void AddPolicies(AuthorizationBuilder policies) =>
                    policies.AddPolicy("planted.read", policy => policy.RequireAuthenticatedUser());
            }
            """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var owners = new ModulePolicyOwners();
        var services = new ServiceCollection();
        return [.. model.ModuleAssemblies
            .Where(assembly => assembly.GetName().Name!.EndsWith(ApiSuffix, StringComparison.Ordinal))
            .OrderBy(assembly => assembly.GetName().Name, StringComparer.Ordinal)
            .SelectMany(api => owners.Register(api, services))];
    }
}
