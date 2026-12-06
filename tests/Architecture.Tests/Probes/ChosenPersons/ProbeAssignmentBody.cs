namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The body of the probe endpoint that takes the chosen learner from its body.</summary>
public sealed record ProbeAssignmentBody(
    Guid Learner,
    Guid Course);
