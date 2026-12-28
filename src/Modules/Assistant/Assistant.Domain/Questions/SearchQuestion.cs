namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

/// <summary>
/// What the course content is searched for, as the caller wrote it. It may be blank or too long: refusing it is the use
/// case's answer, with a code of its own, so ask <see cref="CanBeAsked"/> first.
/// </summary>
public sealed record SearchQuestion : IValueObject<string>
{
    public const int MaximumLength = 1000;

    private SearchQuestion(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it can be asked: it is not blank and not longer than <see cref="MaximumLength"/>.</summary>
    public bool CanBeAsked => !string.IsNullOrWhiteSpace(Value) && Value.Length <= MaximumLength;

    public static SearchQuestion From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new SearchQuestion(value);
    }

    public override string ToString() => Value;
}
