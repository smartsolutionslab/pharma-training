namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The record nested in <see cref="ProbeNestedAssignmentBody"/> that holds the chosen learner.</summary>
public sealed record ProbeNestedAssignmentLearner(
    Guid Learner,
    Guid Assessor);
