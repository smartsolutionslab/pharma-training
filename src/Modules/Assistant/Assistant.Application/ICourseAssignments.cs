using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// Assigns a course through Compliance as the caller (#616 D20): one attempt, since it is a POST; Compliance checks
/// again that the caller may assign courses in the pharmacy, and refuses a learner per learner.
/// </summary>
public interface ICourseAssignments
{
    /// <summary>Assigns the course to the people, due on the date and recurring every so many months if given.</summary>
    Task<Result<CourseAssignmentOutcome>> AssignAsync(
        PharmacyIdentifier pharmacy,
        CourseIdentifier course,
        IReadOnlyList<PersonIdentifier> people,
        DueDate dueDate,
        RecurrenceInterval? recurrence,
        CancellationToken cancellationToken);
}
