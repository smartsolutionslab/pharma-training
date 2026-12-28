using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>The number Editorial gave a course version when it published it, from 1.</summary>
public sealed record CourseVersionNumber : IValueObject<int>
{
    private CourseVersionNumber(int value) => Value = value;

    public int Value { get; }

    public static CourseVersionNumber From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new CourseVersionNumber(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
