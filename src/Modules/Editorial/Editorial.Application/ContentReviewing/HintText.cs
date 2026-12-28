using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;

/// <summary>
/// The text of a checked hint, model output shown as plain text, trimmed: not blank, at most <see cref="MaxLength"/>
/// characters, no nul, no control character but a line break or a tab, and no format character (bidi overrides and
/// isolates, zero-width characters), so a text of zero-width characters alone is refused too. Line and paragraph
/// separators, private-use and unassigned code points are refused as well: none belongs in a hint.
/// </summary>
public sealed record HintText : IValueObject<string>
{
    /// <summary>The longest hint text accepted, after trimming; the instruction asks for at most 300 characters.</summary>
    public const int MaxLength = 1000;

    private HintText(string value) => Value = value;

    public string Value { get; }

    public static HintText From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(text => IsShowable(text.Trim()), "A hint's text cannot be shown.");
        return new HintText(value.Trim());
    }

    /// <summary>Succeeds exactly when <see cref="From"/> would.</summary>
    public static bool TryFrom(
        string? value,
        [NotNullWhen(true)] out HintText? result)
    {
        result = value is not null && IsShowable(value.Trim()) ? new HintText(value.Trim()) : null;
        return result is not null;
    }

    private static bool IsShowable(string text) =>
        text.Length > 0
        && text.Length <= MaxLength
        && !text.Contains('\0', StringComparison.Ordinal)
        && text.EnumerateRunes().All(IsShowable);

    private static bool IsShowable(Rune character) =>
        character.Value is '\n' or '\r' or '\t'
        || (!Rune.IsControl(character) && Rune.GetUnicodeCategory(character) is not (UnicodeCategory.Format
            or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned));
}
