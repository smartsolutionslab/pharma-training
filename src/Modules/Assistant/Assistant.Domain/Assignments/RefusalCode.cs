namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>Compliance's code for why it did not assign a learner (<c>compliance.learner-…</c>), passed on as it came.</summary>
public sealed record RefusalCode : IValueObject<string>
{
    private RefusalCode(string value) => Value = value;

    public string Value { get; }

    public static RefusalCode From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new RefusalCode(value);
    }

    public override string ToString() => Value;
}
