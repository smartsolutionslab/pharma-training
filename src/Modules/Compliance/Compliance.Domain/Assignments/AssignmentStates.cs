namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>What a state on a day means for the pharmacy's compliance.</summary>
public static class AssignmentStates
{
    extension(AssignmentState state)
    {
        /// <summary>
        /// Whether the assignment counts as compliant today: open, in progress or locked is, overdue or cancelled is not,
        /// and a completion (late or not) is while today is on or before its valid-until day.
        /// </summary>
        public bool IsCompliantOn(
            CalendarDate today,
            CalendarDate? validUntil)
        {
            Ensure.That(today).IsNotNull();
            return state switch
            {
                AssignmentState.Open or AssignmentState.InProgress or AssignmentState.Locked => true,
                AssignmentState.Completed or AssignmentState.CompletedLate => validUntil is not null && today <= validUntil,
                _ => false,
            };
        }

        /// <summary>Whether the assignment is still to be done: open, in progress, locked or overdue.</summary>
        public bool IsOpen =>
            state is AssignmentState.Open or AssignmentState.InProgress or AssignmentState.Locked or AssignmentState.Overdue;
    }
}
