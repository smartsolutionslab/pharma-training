namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>
/// A learner's name, as the caller gave it or Compliance's member list holds it. It may be blank or too long: that it
/// names nobody is the use case's answer (<see cref="CanName"/>), which the model is given with its code.
/// </summary>
public sealed record LearnerName : IValueObject<string>
{
    /// <summary>The longest one that can name anything, trimmed.</summary>
    public const int MaximumLength = 200;

    private LearnerName(string value) => Value = value;

    /// <summary>Compares names equal after trimming, collapsing inner whitespace, NFC and case, never in part.</summary>
    public static IEqualityComparer<LearnerName> SameName { get; } = new SameNameComparer();

    public string Value { get; }

    /// <summary>Whether it can name anything: it is not blank and, trimmed, not longer than <see cref="MaximumLength"/>.</summary>
    public bool CanName => !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaximumLength;

    public static LearnerName From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new LearnerName(value);
    }

    public override string ToString() => Value;

    private sealed class SameNameComparer : IEqualityComparer<LearnerName>
    {
        public bool Equals(
            LearnerName? x,
            LearnerName? y)
        {
            if (x is null || y is null) return x is null && y is null;

            return ComparedText.From(x.Value) == ComparedText.From(y.Value);
        }

        public int GetHashCode(LearnerName obj)
        {
            Ensure.That(obj).IsNotNull();
            return ComparedText.From(obj.Value).GetHashCode();
        }
    }
}
