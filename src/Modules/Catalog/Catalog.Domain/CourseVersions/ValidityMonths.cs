using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>How many months a course's certificate stays valid, as Editorial published it. Catalog's consumer never refused one, and a stored row is read back through it, so none is refused here.</summary>
public sealed record ValidityMonths : IValueObject<int>
{
    private ValidityMonths(int value) => Value = value;

    public int Value { get; }

    public static ValidityMonths From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
