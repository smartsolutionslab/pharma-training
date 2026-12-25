namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Where a <see cref="TestAttempt"/> stands: <see cref="AttemptOpen"/> until it is submitted, <see cref="AttemptClosed"/> from then on.</summary>
public abstract record AttemptState;
