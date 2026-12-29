namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class RequestsLiveInCommandsOrQueries : IArchitectureRule
{
    public string Description => "Commands live in a Commands namespace and queries in a Queries namespace.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model);

    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Application/CreatePlanted.cs",
        """
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record CreatePlanted : ICommand<int>;
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        foreach (var type in model.ModuleAssemblies.SelectMany(assembly => assembly.GetTypes()).Where(type => !type.IsInterface))
        {
            var contracts = type.GetInterfaces().Where(contract => contract.IsGenericType).Select(contract => contract.GetGenericTypeDefinition().Name).ToList();
            var space = type.Namespace ?? string.Empty;
            if (contracts.Contains("ICommand`1") && !space.Contains(".Commands", StringComparison.Ordinal))
            {
                yield return $"{type.FullName} is a command outside a Commands namespace.";
            }

            if (contracts.Contains("IQuery`1") && !space.Contains(".Queries", StringComparison.Ordinal))
            {
                yield return $"{type.FullName} is a query outside a Queries namespace.";
            }
        }
    }
}
