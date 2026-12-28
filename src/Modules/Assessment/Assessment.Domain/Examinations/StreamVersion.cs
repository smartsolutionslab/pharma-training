using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Where an event stands in its examination's stream, as Marten counts it, from 1.</summary>
public sealed record StreamVersion : IValueObject<long>
{
    private StreamVersion(long value) => Value = value;

    public long Value { get; }

    public static StreamVersion From(long value)
    {
        Ensure.That(value).AtLeast(1);
        return new StreamVersion(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
