using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>The most events a sweep reads in one page: at least one.</summary>
public sealed record EventLimit : IValueObject<int>
{
    private EventLimit(int value) => Value = value;

    public int Value { get; }

    public static EventLimit From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new EventLimit(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
