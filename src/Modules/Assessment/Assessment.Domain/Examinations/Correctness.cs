using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Whether a copied answer option is a right one: what scoring reads and a learner never sees.</summary>
public sealed record Correctness : IValueObject<bool>
{
    private Correctness(bool value) => Value = value;

    public bool Value { get; }

    public static Correctness From(bool value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
