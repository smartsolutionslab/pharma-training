using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>Every how many months an assignment recurs. Any number is one: which ones are allowed is Compliance's to check.</summary>
public sealed record RecurrenceInterval : IValueObject<int>
{
    private RecurrenceInterval(int value) => Value = value;

    public int Value { get; }

    public static RecurrenceInterval From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
