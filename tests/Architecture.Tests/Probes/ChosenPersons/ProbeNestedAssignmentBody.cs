namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The body of the probe endpoint that takes the chosen learner from a record nested in its body.</summary>
public sealed record ProbeNestedAssignmentBody(
    ProbeNestedAssignmentLearner Assignment,
    Guid Course);
