using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The assignment <see cref="ProbeChosenInANestedRecordBesideAnUnrelatedLearner"/> holds, whose learner the caller chooses.</summary>
public sealed record ProbeAssignmentBesideAnUnrelatedLearner([ChosenPerson("ProbeChosenInANestedRecordBesideAnUnrelatedLearnerHandler checks the caller may ask about the learner")] ProbePersonId Learner);
