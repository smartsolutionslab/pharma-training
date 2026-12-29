using System.Reflection;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class SolutionsGoOnlyToAssessment : IArchitectureRule
{
    public const string AllowedAssembly = "SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application";

    /// <summary>What carries the solutions: the test definition V1 itself, V2's claim check on them and the document it points at (#547).</summary>
    private static readonly Type[] Guarded = [typeof(TestDefinitionPublishedV1), typeof(TestDefinitionPublishedV2), typeof(TestDefinitionContentV1)];

    public string Description => $"Only Assessment's Application ({AllowedAssembly}, matched by its exact name) may have a *Consumer with a method that takes {nameof(TestDefinitionPublishedV1)}, which carries every question's solution (docs/domain/README.md), {nameof(TestDefinitionPublishedV2)}, which carries a URL to them, or {nameof(TestDefinitionContentV1)}, the document that URL points at (#547, docs/adr/0054). It checks Wolverine consumers only: what an endpoint answers is not checked here.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model);

    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Application/PlantedConsumer.cs",
        """
        using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed class PlantedConsumer
        {
            public void Handle(TestDefinitionPublishedV1 message)
            {
            }
        }
        """);

    public static IEnumerable<string> Violations(
        IEnumerable<Type> types,
        string allowedAssembly)
    {
        Ensure.That(types).IsNotNull();
        Ensure.That(allowedAssembly).IsNotNullOrWhiteSpace();

        foreach (var type in types.Where(type => type.IsClass
            && type.Name.EndsWith("Consumer", StringComparison.Ordinal)
            && !string.Equals(type.Assembly.GetName().Name, allowedAssembly, StringComparison.Ordinal)))
        {
            var taken = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                .SelectMany(method => method.GetParameters())
                .Select(parameter => parameter.ParameterType)
                .Where(Guarded.Contains)
                .Distinct()
                .Select(guarded => guarded.Name)
                .Order(StringComparer.Ordinal)
                .ToList();
            if (taken.Count > 0)
            {
                yield return $"{type.FullName} in {type.Assembly.GetName().Name} takes {string.Join(", ", taken)}; only Assessment may receive the questions' solutions.";
            }
        }
    }

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return Violations(model.ModuleAssemblies.SelectMany(assembly => assembly.GetTypes()), AllowedAssembly);
    }
}
