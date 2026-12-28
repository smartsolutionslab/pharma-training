using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Queries;

/// <summary>
/// The compliance rate (#34, as the owner decided on PR #254): the share of the matrix's cells that are compliant today.
/// An open, in-progress or locked cell is compliant, an overdue one is not, and a completed one (late or not) is compliant
/// while today is on or before its valid-until day; without a cell there is no rate. A cell is open until it is completed
/// (#614): open, in progress, locked or overdue, as a learner's active assignments are.
/// </summary>
public class AssignmentTallyTests
{
    private static readonly CalendarDate Today = CalendarDate.From(new DateOnly(2026, 11, 23));

    [Fact]
    public void Open_in_progress_and_locked_cells_are_compliant_and_an_overdue_one_is_not()
    {
        var tally = AssignmentTally.Of(
            [Cell(AssignmentState.Open), Cell(AssignmentState.InProgress), Cell(AssignmentState.Locked), Cell(AssignmentState.Overdue)],
            Today);

        tally.Assignments.Value.ShouldBe(4);
        tally.Compliant.Value.ShouldBe(3);
        tally.Overdue.Value.ShouldBe(1);
        (tally.ComplianceRate?.Value).ShouldBe(0.75);
    }

    [Fact]
    public void A_completed_cell_is_compliant_on_its_last_valid_day_and_not_the_day_after()
    {
        IEnumerable<ComplianceMatrixCell> cells =
        [
            Cell(AssignmentState.Completed, validUntil: new DateOnly(2026, 11, 23)),
            Cell(AssignmentState.CompletedLate, validUntil: new DateOnly(2026, 11, 22)),
        ];
        var tally = AssignmentTally.Of(cells, Today);

        tally.Assignments.Value.ShouldBe(2);
        tally.Compliant.Value.ShouldBe(1);
        tally.Overdue.Value.ShouldBe(0);
        (tally.ComplianceRate?.Value).ShouldBe(0.5);
    }

    [Fact]
    public void A_fully_trained_team_is_entirely_compliant()
    {
        IEnumerable<ComplianceMatrixCell> cells =
        [
            Cell(AssignmentState.Completed, validUntil: new DateOnly(2027, 11, 10)),
            Cell(AssignmentState.CompletedLate, validUntil: new DateOnly(2027, 1, 5)),
            Cell(AssignmentState.Completed, validUntil: new DateOnly(2026, 11, 23)),
        ];
        var tally = AssignmentTally.Of(cells, Today);

        tally.Assignments.Value.ShouldBe(3);
        tally.Compliant.Value.ShouldBe(3);
        tally.Overdue.Value.ShouldBe(0);
        (tally.ComplianceRate?.Value).ShouldBe(1.0);
    }

    [Fact]
    public void Every_cell_not_yet_completed_is_open_an_overdue_one_included()
    {
        IEnumerable<ComplianceMatrixCell> cells =
        [
            Cell(AssignmentState.Open),
            Cell(AssignmentState.InProgress),
            Cell(AssignmentState.Locked),
            Cell(AssignmentState.Overdue),
            Cell(AssignmentState.Completed, validUntil: new DateOnly(2027, 11, 10)),
            Cell(AssignmentState.CompletedLate, validUntil: new DateOnly(2026, 11, 22)),
        ];
        var tally = AssignmentTally.Of(cells, Today);

        tally.Open.Value.ShouldBe(4);
        tally.Overdue.Value.ShouldBe(1);
    }

    [Fact]
    public void No_cells_leave_no_rate()
    {
        var tally = AssignmentTally.Of([], Today);

        tally.Assignments.Value.ShouldBe(0);
        tally.Compliant.Value.ShouldBe(0);
        tally.Overdue.Value.ShouldBe(0);
        tally.Open.Value.ShouldBe(0);
        tally.ComplianceRate.ShouldBeNull();
    }

    private static ComplianceMatrixCell Cell(
        AssignmentState state,
        DateOnly? validUntil = null) =>
        new(
            CourseIdentifier.From(Guid.CreateVersion7()),
            AssignmentIdentifier.New(),
            state,
            DueDate.From(new DateOnly(2026, 12, 15)),
            null,
            validUntil is { } day ? CalendarDate.From(day) : null);
}
