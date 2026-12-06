using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query whose acting people are marked, on the record's parameter and on a property of its own, and whose
/// colleague is a person the model may choose, marked so with a reason naming its handler.
/// </summary>
public sealed record ProbeToolQueryTakingTheActorFromTheCaller(
    string Text,
    [ActingPerson] ProbePersonId By,
    [ChosenPerson("ProbeToolQueryTakingTheActorFromTheCallerHandler checks the caller may ask about the colleague")] ProbePersonId Colleague) : IQuery<Result<string, ApiError>>
{
    [ActingPerson]
    public required ProbePersonId RequestedBy { get; init; }
}
