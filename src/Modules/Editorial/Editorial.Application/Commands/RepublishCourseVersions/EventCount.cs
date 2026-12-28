using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;

/// <summary>How many events of one kind a republish sent: none or more. It prints as the number, as the run's log line shows it.</summary>
public sealed record EventCount : IValueObject<int>
{
    private EventCount(int value) => Value = value;

    public int Value { get; }

    public static EventCount From(int value)
    {
        Ensure.That(value).AtLeast(0);
        return new EventCount(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
