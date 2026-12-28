using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;

/// <summary>The share of a tally's cells that are compliant, from 0 to 1; a tally without a cell has none.</summary>
public sealed record ComplianceRate : IValueObject<double>
{
    private ComplianceRate(double value) => Value = value;

    public double Value { get; }

    /// <summary>The share <paramref name="compliant"/> is of <paramref name="assignments"/>, or none of no cell.</summary>
    public static ComplianceRate? Of(
        AssignmentCount compliant,
        AssignmentCount assignments)
    {
        Ensure.That(compliant).IsNotNull();
        Ensure.That(assignments).IsNotNull();
        Ensure.That(compliant.Value).InRange(0, assignments.Value);

        return assignments.Value == 0 ? null : new ComplianceRate((double)compliant.Value / assignments.Value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
