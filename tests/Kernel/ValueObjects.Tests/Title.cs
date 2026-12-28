namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

/// <summary>A value object over a text that is not blank.</summary>
internal sealed record Title : IValueObject<string>
{
    private Title(string value) => Value = value;

    public string Value { get; }

    public static Title From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new Title(value);
    }
}
