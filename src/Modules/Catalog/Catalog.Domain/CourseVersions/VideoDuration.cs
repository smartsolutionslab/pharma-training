using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>The required viewing length of a video chapter in seconds, as Editorial published it. Catalog's consumer never refused one, and a stored row is read back through it, so none is refused here.</summary>
public sealed record VideoDuration : IValueObject<int>
{
    private VideoDuration(int value) => Value = value;

    public int Value { get; }

    public static VideoDuration From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
