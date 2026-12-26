using System.Reflection;
using Xunit.v3;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Every test class here says which change can alter what it checks (#784, docs/adr/0066), so a pull request's CI runs
/// the classes its change needs: <c>[Trait("Module", "&lt;Module&gt;")]</c>, once per module whose change can alter it;
/// <c>[Trait("Module", "All")]</c> when any module's can; or <c>[Trait("Scope", "Platform")]</c> when only shared code
/// can. A module is a directory of <c>src/Modules</c>, so a misspelt one, which no change would ever select, fails too.
/// It runs without the application.
/// </summary>
[Trait("Module", "All")]
public class IntegrationClassTraitsTests
{
    private const string Unknown = "no trait says which change can alter it";

    private static readonly string ModulesDirectory = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "Modules"));

    [Fact]
    public void Every_test_class_says_which_change_can_alter_it()
    {
        var modules = Modules();
        var classes = typeof(IntegrationClassTraitsTests).Assembly.GetExportedTypes().Where(IsTestClass).ToList();
        classes.ShouldContain(typeof(IntegrationClassTraitsTests));

        var problems = classes
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .Select(type => (type.Name, Problem: Problem(Traits(type), modules)))
            .Where(found => found.Problem.Length > 0)
            .Select(found => $"{found.Name}: {found.Problem}")
            .ToList();

        problems.ShouldBeEmpty("AGENTS.md, CI scope: tag a class with the modules whose change can alter it, or All when in doubt.");
    }

    [Theory]
    [InlineData("Module=Billing")]
    [InlineData("Module=Billing", "Module=Shipping")]
    [InlineData("Module=All")]
    [InlineData("Scope=Platform")]
    public void The_modules_all_of_them_or_the_platform_alone_are_a_declaration(params string[] traits) =>
        Problem(traits, ["Billing", "Shipping"]).ShouldBeEmpty();

    [Theory]
    [InlineData(Unknown)]
    [InlineData(Unknown, "Category=Slow")]
    [InlineData("Module=Biling names no module", "Module=Biling")]
    [InlineData("Module=billing names no module", "Module=billing")]
    [InlineData("Scope=Shared is not Scope=Platform", "Scope=Shared")]
    [InlineData("Module=All stands alone", "Module=All", "Module=Billing")]
    [InlineData("Scope=Platform stands alone", "Module=Billing", "Scope=Platform")]
    public void Anything_else_is_named(
        string problem,
        params string[] traits) =>
        Problem(traits, ["Billing", "Shipping"]).ShouldContain(problem, Case.Sensitive);

    /// <summary>
    /// The AppHost finds the services by listing <c>src/Services</c>, a module's own path to affected.sh, so any module's
    /// change can alter the model these classes build over every service (#842).
    /// </summary>
    [Theory]
    [InlineData(typeof(AppHostBlobContainersTests))]
    [InlineData(typeof(AppHostComputeTests))]
    [InlineData(typeof(AppHostForwardedHeadersTests))]
    [InlineData(typeof(AppHostKeycloakTests))]
    [InlineData(typeof(AppHostMigrationsTests))]
    [InlineData(typeof(AppHostPostgresTests))]
    public void A_class_that_reads_every_service_from_the_AppHosts_model_runs_with_any_module(Type type) =>
        Traits(type).ShouldBe(["Module=All"]);

    /// <summary>What is wrong with a class's traits, each as <c>Name=Value</c>, or an empty string.</summary>
    private static string Problem(
        IReadOnlyList<string> traits,
        IReadOnlyList<string> modules)
    {
        var declared = traits.Where(trait =>
            trait.StartsWith("Module=", StringComparison.Ordinal)
            || trait.StartsWith("Scope=", StringComparison.Ordinal)).ToList();
        if (declared.Count == 0) return Unknown;

        foreach (var trait in declared)
        {
            if (trait is "Module=All" or "Scope=Platform")
            {
                if (declared.Count > 1) return $"{trait} stands alone";
            }
            else if (trait.StartsWith("Scope=", StringComparison.Ordinal))
            {
                return $"{trait} is not Scope=Platform";
            }
            else if (!modules.Contains(trait["Module=".Length..], StringComparer.Ordinal))
            {
                return $"{trait} names no module of src/Modules";
            }
        }

        return string.Empty;
    }

    private static bool IsTestClass(Type type) =>
        !type.IsAbstract && type.GetMethods().Any(method => method.GetCustomAttributes().OfType<IFactAttribute>().Any());

    private static List<string> Traits(Type type) =>
        [.. type.GetCustomAttributes<TraitAttribute>().Select(trait => $"{trait.Name}={trait.Value}")];

    private static List<string> Modules() =>
        [.. Directory.EnumerateDirectories(ModulesDirectory).Select(directory => Path.GetFileName(directory))];
}
