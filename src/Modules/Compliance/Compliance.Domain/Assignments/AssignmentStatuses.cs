namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>What a stored status shows on a day, together with the assignment's other facts.</summary>
public static class AssignmentStatuses
{
    extension(AssignmentStatus status)
    {
        /// <summary>
        /// The state on that day: a completed assignment is late when its completion missed the due date, an unfinished
        /// one is overdue once the due date has passed, and a locked test shows only while it is in progress.
        /// </summary>
        public AssignmentState StateOn(
            CalendarDate today,
            DueDate dueDate,
            TestAccess testAccess,
            AssignmentCompletion completion)
        {
            Ensure.That(today).IsNotNull();
            Ensure.That(dueDate).IsNotNull();
            Ensure.That(completion).IsNotNull();

            return status switch
            {
                AssignmentStatus.Cancelled => AssignmentState.Cancelled,
                AssignmentStatus.Completed when completion is CompletedWith { At: var at } && dueDate.IsMissedBy(at) => AssignmentState.CompletedLate,
                AssignmentStatus.Completed => AssignmentState.Completed,
                _ when today > dueDate.AsDate() => AssignmentState.Overdue,
                AssignmentStatus.InProgress when testAccess == TestAccess.LockedAfterFailedAttempts => AssignmentState.Locked,
                AssignmentStatus.InProgress => AssignmentState.InProgress,
                _ => AssignmentState.Open,
            };
        }
    }
}
