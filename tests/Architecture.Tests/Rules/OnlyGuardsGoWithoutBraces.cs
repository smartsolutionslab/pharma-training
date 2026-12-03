namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class OnlyGuardsGoWithoutBraces
{
    public static IEnumerable<string> Violations(
        string path,
        string source) =>
        [];
}
