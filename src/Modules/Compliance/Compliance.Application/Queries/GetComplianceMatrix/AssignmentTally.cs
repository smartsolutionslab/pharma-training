using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;

/// <summary>
/// The matrix's cells counted, how many of them are compliant today (<see cref="AssignmentStates"/>), how many overdue
/// and how many open. The compliance rate is the share of compliant cells; without a cell there is no rate.
/// </summary>
public sealed record AssignmentTally(
    AssignmentCount Assignments,
    AssignmentCount Compliant,
    AssignmentCount Overdue,
    AssignmentCount Open)
{
    public ComplianceRate? ComplianceRate => ComplianceRate.Of(Compliant, Assignments);

    public static AssignmentTally Of(
        IEnumerable<ComplianceMatrixCell> cells,
        CalendarDate today)
    {
        Ensure.That(cells).IsNotNull();
        Ensure.That(today).IsNotNull();

        var assignments = 0;
        var compliant = 0;
        var overdue = 0;
        var open = 0;
        foreach (var cell in cells)
        {
            assignments++;
            if (cell.State.IsCompliantOn(today, cell.ValidUntil))
            {
                compliant++;
            }

            if (cell.State == AssignmentState.Overdue)
            {
                overdue++;
            }

            if (cell.State.IsOpen)
            {
                open++;
            }
        }

        return new AssignmentTally(
            AssignmentCount.From(assignments),
            AssignmentCount.From(compliant),
            AssignmentCount.From(overdue),
            AssignmentCount.From(open));
    }
}
