using System.Buffers;
using System.Text;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>
/// What a name or title is compared by, ignoring case: trimmed, its inner whitespace collapsed to one space and
/// normalised to NFC. Two are equal in full, never in part. Text that is no valid UTF-16 (a lone surrogate) cannot be
/// normalised and is kept as collapsed, which no valid text equals.
/// </summary>
internal sealed record ComparedText : IValueObject<string>
{
    private ComparedText(string value) => Value = value;

    public string Value { get; }

    public static ComparedText From(string value)
    {
        Ensure.That(value).IsNotNull();

        var collapsed = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return new ComparedText(IsValidUtf16(collapsed) ? collapsed.Normalize(NormalizationForm.FormC) : collapsed);
    }

    public bool Equals(ComparedText? other) =>
        other is not null && StringComparer.OrdinalIgnoreCase.Equals(Value, other.Value);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    private static bool IsValidUtf16(string text)
    {
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var consumed) != OperationStatus.Done) return false;

            rest = rest[consumed..];
        }

        return true;
    }
}
