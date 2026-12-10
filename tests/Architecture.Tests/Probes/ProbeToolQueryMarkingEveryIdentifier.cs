using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query whose persons, under D12's names (#721), are all marked: the caller who acts and chosen colleagues.</summary>
public sealed record ProbeToolQueryMarkingEveryIdentifier(
    [ActingPerson] ProbePersonIdentifier By,
    [ChosenPerson("ProbeToolQueryMarkingEveryIdentifierHandler checks the caller works with each colleague")] IReadOnlyList<ProbePersonIdentifier> ColleagueIdentifiers) : IQuery<Result<string, ApiError>>;
