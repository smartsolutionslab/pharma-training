namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.AskTheModel;

/// <summary>What the model is asked: a text that is not blank. It goes with the sample query.</summary>
public sealed record Question : IValueObject<string>
{
    private Question(string value) => Value = value;

    public string Value { get; }

    public static Question From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new Question(value);
    }

    public override string ToString() => Value;
}
