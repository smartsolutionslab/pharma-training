using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A course version's number within its course, as Editorial gave it; a higher number is a newer version. Catalog's
/// consumer never refused one, and a stored row is read back through it, so none is refused here.
/// </summary>
public sealed record VersionNumber : IValueObject<int>, IComparable<VersionNumber>
{
    private VersionNumber(int value) => Value = value;

    public int Value { get; }

    public static VersionNumber From(int value) => new(value);

    public static bool operator <(
        VersionNumber? left,
        VersionNumber? right) => Compare(left, right) < 0;

    public static bool operator <=(
        VersionNumber? left,
        VersionNumber? right) => Compare(left, right) <= 0;

    public static bool operator >(
        VersionNumber? left,
        VersionNumber? right) => Compare(left, right) > 0;

    public static bool operator >=(
        VersionNumber? left,
        VersionNumber? right) => Compare(left, right) >= 0;

    /// <summary>Orders by number; no number at all comes before every number.</summary>
    public int CompareTo(VersionNumber? other) => other is null ? 1 : Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

    private static int Compare(
        VersionNumber? left,
        VersionNumber? right) =>
        left is null ? (right is null ? 0 : -1) : left.CompareTo(right);
}
