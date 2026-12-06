using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The assignment <see cref="ProbeChosenInANestedRecordFromTheRoute"/> holds, whose learner the caller chooses.</summary>
public sealed record ProbeAssignmentFromRoute(
    [ChosenPerson("ProbeChosenInANestedRecordFromTheRouteHandler checks the caller may ask about the learner")] ProbePersonId Learner,
    ProbePersonId Assessor);
