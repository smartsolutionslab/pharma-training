namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>An answer option, and whether it is the correct one.</summary>
public sealed record DemoOption(
    string Text,
    bool Correct);
