using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>A chapter's 1-based reading order, as Editorial published it. Catalog's consumer never refused one, and a stored row is read back through it, so none is refused here.</summary>
public sealed record ChapterPosition : IValueObject<int>
{
    private ChapterPosition(int value) => Value = value;

    public int Value { get; }

    public static ChapterPosition From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
