using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query whose learner, a raw Guid, is bound from the caller and whose colleagues the model may choose.</summary>
public sealed record ProbeToolQueryMarkingEveryPerson(
    [ActingPerson] Guid Learner,
    [ChosenPerson("ProbeToolQueryMarkingEveryPersonHandler checks the caller works with each colleague")] IReadOnlyList<ProbePersonId> Colleagues) : IQuery<Result<string, ApiError>>;
