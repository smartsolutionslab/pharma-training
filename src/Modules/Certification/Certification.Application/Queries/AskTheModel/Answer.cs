namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.AskTheModel;

/// <summary>What the model answered: untrusted text. It goes with the sample query.</summary>
public sealed record Answer : IValueObject<string>
{
    private Answer(string value) => Value = value;

    public string Value { get; }

    public static Answer From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new Answer(value);
    }

    public override string ToString() => Value;
}
