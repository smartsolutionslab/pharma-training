using System.Globalization;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

/// <summary>How many months a completed course version stays valid, as Editorial sent it: at least one.</summary>
public sealed record ValidityMonths : IValueObject<int>
{
    private ValidityMonths(int value) => Value = value;

    public int Value { get; }

    public static ValidityMonths From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new ValidityMonths(value);
    }

    /// <summary>The last day a completion at that instant keeps the course valid: its day in Germany, this many months on.</summary>
    public CalendarDate ValidUntil(Timestamp completedAt)
    {
        Ensure.That(completedAt).IsNotNull();
        return CalendarDate.From(completedAt.DayInGermany().Value.AddMonths(Value));
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
