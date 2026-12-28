using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;

/// <summary>How many of the matrix's cells a tally counted; never fewer than none.</summary>
public sealed record AssignmentCount : IValueObject<int>
{
    private AssignmentCount(int value) => Value = value;

    public int Value { get; }

    public static AssignmentCount From(int value)
    {
        Ensure.That(value).AtLeast(0);
        return new AssignmentCount(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
