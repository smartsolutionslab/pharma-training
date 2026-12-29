using System.Reflection;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// What the project's own rules and their tests read beside fabric's model. It has a file of its own so that an upgrade
/// finds one word changed in <c>ArchitectureModel.cs</c>, <c>partial</c>.
/// </summary>
public sealed partial class ArchitectureModel
{
    /// <summary>The assemblies of the project's own code that are not a module's, which the architecture tests load.</summary>
    private static readonly string[] UnprefixedProjectAssemblies = ["BuildingBlocks", "Contracts", "ServiceDefaults"];

    private static readonly Lazy<IReadOnlyList<Assembly>> LoadedProjectAssemblies = new(() =>
        [.. Directory.EnumerateFiles(AppContext.BaseDirectory, "SmartSolutionsLab.PharmaTraining.*.dll")
            .Order(StringComparer.Ordinal)
            .Select(Assembly.LoadFrom)
            .Concat(UnprefixedProjectAssemblies.Select(Assembly.Load))]);

    private IReadOnlyList<Assembly>? givenProjectAssemblies;

    /// <summary>
    /// Every assembly of the project's own code the architecture tests load: the modules', and the Kernel's,
    /// BuildingBlocks' (its Domain and EventSourcing too), Contracts', ServiceDefaults' and each service host's, which
    /// compiles src/Host. On a probe, whose root is not the project's, the modules it plants.
    /// </summary>
    public IReadOnlyList<Assembly> ProjectAssemblies =>
        givenProjectAssemblies ?? (Root == Repository.Root ? LoadedProjectAssemblies.Value : ModuleAssemblies);

    /// <summary>A model of the given assemblies, for a rule's test to run it over its probes.</summary>
    public static ArchitectureModel Of(
        IReadOnlyList<Assembly> moduleAssemblies,
        IReadOnlyList<Assembly> projectAssemblies) =>
        new(
            Repository.Root,
            () => moduleAssemblies,
            () => Tests.Sources.All,
            (entryPoints, environment) => entryPoints.Select(entryPoint => MappedHosts.Of(entryPoint, environment)),
            () => ServiceHostEntryPoints.All)
        {
            givenProjectAssemblies = projectAssemblies,
        };
}
