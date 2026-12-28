using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Where a copied question stands in its test, or an option in its question, counted from 1 in Editorial's order.</summary>
public sealed record CopyPosition : IValueObject<int>
{
    private CopyPosition(int value) => Value = value;

    public int Value { get; }

    public static CopyPosition From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new CopyPosition(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
