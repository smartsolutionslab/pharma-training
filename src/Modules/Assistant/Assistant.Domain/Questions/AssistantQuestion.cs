namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

/// <summary>
/// A question to the assistant, as the caller wrote it. It may be blank or too long: refusing it is the use case's
/// answer, with a code of its own, so ask <see cref="CanBeAsked"/> first.
/// </summary>
public sealed record AssistantQuestion : IValueObject<string>
{
    public const int MaximumLength = 4000;

    private AssistantQuestion(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it can be asked: it is not blank and not longer than <see cref="MaximumLength"/>.</summary>
    public bool CanBeAsked => !string.IsNullOrWhiteSpace(Value) && Value.Length <= MaximumLength;

    public static AssistantQuestion From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new AssistantQuestion(value);
    }

    public override string ToString() => Value;
}
