using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>A place in Marten's sequence of all the module's events (<c>seq_id</c>), from which a sweep reads on; 0 is before the first.</summary>
public sealed record EventSequence : IValueObject<long>
{
    private EventSequence(long value) => Value = value;

    public long Value { get; }

    public static EventSequence From(long value)
    {
        Ensure.That(value).AtLeast(0);
        return new EventSequence(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
