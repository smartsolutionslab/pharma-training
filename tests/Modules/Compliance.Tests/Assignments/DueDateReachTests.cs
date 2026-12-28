using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>
/// #698: an assignment is never due more than ten years after today in Germany, a rule of the assignment itself, not
/// only of the handlers that assign or change it, so no path around them stores one.
/// </summary>
public class DueDateReachTests
{
    private static readonly Timestamp Monday =
        Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1)));
    private static readonly CalendarDate Today = Monday.DayInGermany();

    [Fact]
    public void An_assignment_due_more_than_ten_years_ahead_is_refused()
    {
        var assigned = Assign(DueDate.On(CalendarDate.From(Today.Value.AddYears(10).AddDays(1))));

        (assigned is AssignmentError).ShouldBeTrue("an assignment due more than ten years ahead was created");
    }

    [Fact]
    public void A_due_date_changed_to_more_than_ten_years_ahead_is_refused()
    {
        var assignment = Assign(DueDate.On(CalendarDate.From(Today.Value.AddDays(30)))).ShouldSucceed();

        var changed = assignment.ChangeDueDate(
            DueDate.On(CalendarDate.From(Today.Value.AddYears(10).AddDays(1))),
            PersonIdentifier.From(Guid.CreateVersion7()),
            null,
            Monday);

        (changed is AssignmentError).ShouldBeTrue("a due date more than ten years ahead was accepted");
    }

    [Fact]
    public void A_due_date_exactly_ten_years_ahead_is_accepted() =>
        Assign(DueDate.On(CalendarDate.From(Today.Value.AddYears(10)))).ShouldSucceed();

    [Fact]
    public void The_refusal_names_the_due_date_too_far_ahead()
    {
        var dueDate = DueDate.On(CalendarDate.From(Today.Value.AddYears(10).AddDays(1)));

        Assign(dueDate).ShouldBeRefused().ShouldBe(AssignmentErrors.DueDateTooFar(dueDate));
    }

    private static Result<Assignment, AssignmentError> Assign(DueDate dueDate) =>
        Assignment.Assign(
            AssignmentIdentifier.New(),
            PersonIdentifier.From(Guid.CreateVersion7()),
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            dueDate,
            null,
            PersonIdentifier.From(Guid.CreateVersion7()),
            Monday);
}
