using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>
/// A course's description, the teaser its card shows (#503, docs/adr/0051): 1 to <see cref="MaxLength"/> characters,
/// counted before trimming as <see cref="CourseTitle"/> counts, not blank, and plain text that holds no control character
/// but a line break or a tab, and no format character, separator, private-use or unassigned code point or unpaired
/// surrogate. Stored trimmed. <see cref="From"/> guards a value the code already trusts; <see cref="TryFrom"/> checks a
/// caller's and succeeds exactly when <see cref="From"/> would.
/// </summary>
public sealed record CourseDescription : IValueObject<string>
{
    public const int MaxLength = 500;

    private const string Message = "A description is 1 to 500 characters of plain text.";

    private CourseDescription(string value) => Value = value;

    public string Value { get; }

    public static CourseDescription From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(IsValid, Message);
        return new CourseDescription(value.Trim());
    }

    public static bool TryFrom(
        string? value,
        [NotNullWhen(true)] out CourseDescription? result)
    {
        result = value is not null && IsValid(value) ? new CourseDescription(value.Trim()) : null;
        return result is not null;
    }

    public override string ToString() => Value;

    private static bool IsValid(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength && PlainText.IsPlain(
            value,
            allowLineBreaksAndTabs: true);
}
