namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>The scope of a rule of the project's own that reads the workflows under <c>.github/workflows</c>.</summary>
public static class WorkflowScope
{
    /// <summary>Every workflow; the project always has some.</summary>
    public static RuleScope All => RuleScope.Of("the workflows under .github/workflows", Workflows.Names());

    /// <summary>The workflows of these file names, each of which has to be there.</summary>
    public static RuleScope Of(params string[] names) =>
        RuleScope.Without(names
            .Except(Workflows.Names(), StringComparer.Ordinal)
            .Select(name => $".github/workflows/{name}: there is no such workflow"));
}
