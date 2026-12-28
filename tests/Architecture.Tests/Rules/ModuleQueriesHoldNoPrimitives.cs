namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public abstract class ModuleQueriesHoldNoPrimitives(string module) : IArchitectureRule
{
    public string Description =>
        $"The {module} module is strict: no query holds a primitive; it takes the module's value objects, which bind themselves from the request.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModule(model, module);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return PrimitiveBoundary.QueryViolations([.. model.AssembliesOf(module)]);
    }
}
