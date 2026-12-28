using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>Where a chapter stands in the reading order of its course version, from 1.</summary>
public sealed record ChapterPosition : IValueObject<int>
{
    private ChapterPosition(int value) => Value = value;

    public int Value { get; }

    public static ChapterPosition From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new ChapterPosition(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
