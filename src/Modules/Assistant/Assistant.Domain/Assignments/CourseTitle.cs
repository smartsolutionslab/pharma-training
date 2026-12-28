namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>
/// A course's title, as the caller or the catalog wrote it. It may be blank or too long: that it names no course is the
/// use case's answer (<see cref="CanName"/>), which the model is given with its code.
/// </summary>
public sealed record CourseTitle : IValueObject<string>
{
    /// <summary>The longest one that can name anything, trimmed.</summary>
    public const int MaximumLength = 200;

    private CourseTitle(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it can name anything: it is not blank and, trimmed, not longer than <see cref="MaximumLength"/>.</summary>
    public bool CanName => !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaximumLength;

    public static CourseTitle From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new CourseTitle(value);
    }

    /// <summary>Whether both name the same course: equal after trimming, collapsing inner whitespace, NFC and case.</summary>
    public bool IsSameTitleAs(CourseTitle other)
    {
        Ensure.That(other).IsNotNull();
        return ComparedText.From(Value) == ComparedText.From(other.Value);
    }

    public override string ToString() => Value;
}
