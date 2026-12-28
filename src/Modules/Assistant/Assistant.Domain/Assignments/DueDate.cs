using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>The day an assignment is due. Any day is one: whether it is past or too far off is Compliance's to check.</summary>
public sealed record DueDate : IValueObject<DateOnly>
{
    private DueDate(DateOnly value) => Value = value;

    public DateOnly Value { get; }

    public static DueDate From(DateOnly value) => new(value);

    public override string ToString() => Value.ToString("O", CultureInfo.InvariantCulture);
}
