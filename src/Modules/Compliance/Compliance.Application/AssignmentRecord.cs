using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;

/// <summary>
/// An assignment as the queries over many of them read it: what its state follows from and what a row or cell shows,
/// without its history (#704).
/// </summary>
public sealed record AssignmentRecord(
    AssignmentIdentifier Id,
    PersonIdentifier Learner,
    CourseIdentifier Course,
    Timestamp AssignedAt,
    DueDate DueDate,
    AssignmentStatus Status,
    TestAccess TestAccess,
    AssignmentCompletion Completion)
{
    /// <summary>What the dashboard shows on that day, by the rule <see cref="Assignment.StateOn"/> uses.</summary>
    public AssignmentState StateOn(CalendarDate today) => Status.StateOn(today, DueDate, TestAccess, Completion);
}
