namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>A copied question's text, as Editorial published it: never blank.</summary>
public sealed record QuestionText : IValueObject<string>
{
    private QuestionText(string value) => Value = value;

    public string Value { get; }

    public static QuestionText From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new QuestionText(value);
    }

    public override string ToString() => Value;
}
