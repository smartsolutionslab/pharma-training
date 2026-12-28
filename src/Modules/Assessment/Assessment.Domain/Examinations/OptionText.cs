namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>A copied answer option's text, as Editorial published it: never blank.</summary>
public sealed record OptionText : IValueObject<string>
{
    private OptionText(string value) => Value = value;

    public string Value { get; }

    public static OptionText From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new OptionText(value);
    }

    public override string ToString() => Value;
}
