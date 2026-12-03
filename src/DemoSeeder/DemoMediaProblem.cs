namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>What is wrong with an item of the media manifest: its id, the field by its name in the JSON, and why.</summary>
public sealed record DemoMediaProblem(
    string Item,
    string Field,
    string Reason)
{
    public override string ToString() => $"{Item}: {Field} {Reason}";
}
