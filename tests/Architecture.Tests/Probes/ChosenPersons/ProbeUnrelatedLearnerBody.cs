namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A body that holds a learner, but in a mentor's record, not at the assignment's: it does not fill the assignment's learner.</summary>
public sealed record ProbeUnrelatedLearnerBody(
    ProbeMentorship Mentorship,
    Guid Course);
