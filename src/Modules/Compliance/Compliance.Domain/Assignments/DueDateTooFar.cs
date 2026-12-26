namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>An assignment is due further ahead than <see cref="DueDate.MaximumYearsAhead"/> years: the caller's mistake, not a plan.</summary>
public sealed record DueDateTooFar(DueDate DueDate)
    : DomainError("compliance.due-date-too-far", "The due date is more than 10 years in the future.");
