namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The record in <see cref="ProbeUnrelatedLearnerBody"/> whose learner is not the assignment's.</summary>
public sealed record ProbeMentorship(
    Guid Learner,
    Guid Mentor);
