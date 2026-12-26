using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>#698: what a state means for compliance is the domain's rule, which the matrix's tally counts.</summary>
public class AssignmentStatesTests
{
    private static readonly CalendarDate Today = CalendarDate.From(new DateOnly(2027, 3, 1));

    [Theory]
    [InlineData(AssignmentState.Open, true)]
    [InlineData(AssignmentState.InProgress, true)]
    [InlineData(AssignmentState.Locked, true)]
    [InlineData(AssignmentState.Overdue, false)]
    [InlineData(AssignmentState.Cancelled, false)]
    public void An_unfinished_assignment_is_compliant_unless_it_is_overdue_or_cancelled(
        AssignmentState state,
        bool compliant) =>
        state.IsCompliantOn(Today, null).ShouldBe(compliant);

    [Theory]
    [InlineData(AssignmentState.Completed, 0, true)]
    [InlineData(AssignmentState.Completed, 1, true)]
    [InlineData(AssignmentState.Completed, -1, false)]
    [InlineData(AssignmentState.CompletedLate, 0, true)]
    [InlineData(AssignmentState.CompletedLate, -1, false)]
    public void A_completion_is_compliant_through_its_valid_until_day(
        AssignmentState state,
        int validUntilFromToday,
        bool compliant) =>
        state.IsCompliantOn(Today, CalendarDate.From(Today.Value.AddDays(validUntilFromToday))).ShouldBe(compliant);

    [Theory]
    [InlineData(AssignmentState.Completed)]
    [InlineData(AssignmentState.CompletedLate)]
    public void A_completion_without_a_valid_until_day_is_not_compliant(AssignmentState state) =>
        state.IsCompliantOn(Today, null).ShouldBeFalse();

    [Theory]
    [InlineData(AssignmentState.Open, true)]
    [InlineData(AssignmentState.InProgress, true)]
    [InlineData(AssignmentState.Locked, true)]
    [InlineData(AssignmentState.Overdue, true)]
    [InlineData(AssignmentState.Completed, false)]
    [InlineData(AssignmentState.CompletedLate, false)]
    [InlineData(AssignmentState.Cancelled, false)]
    public void An_assignment_is_open_until_it_is_completed_or_cancelled(
        AssignmentState state,
        bool open) =>
        state.IsOpen.ShouldBe(open);
}
