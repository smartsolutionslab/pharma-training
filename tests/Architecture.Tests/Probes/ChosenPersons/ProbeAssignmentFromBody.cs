using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The assignment <see cref="ProbeChosenInANestedRecordFromTheBody"/> holds, whose learner the caller chooses.</summary>
public sealed record ProbeAssignmentFromBody(
    [ChosenPerson("ProbeChosenInANestedRecordFromTheBodyHandler checks the caller may ask about the learner")] ProbePersonId Learner,
    ProbePersonId Assessor);
