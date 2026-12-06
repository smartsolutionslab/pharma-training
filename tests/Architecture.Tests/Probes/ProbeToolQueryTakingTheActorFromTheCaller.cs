using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query whose acting people are marked, on the record's parameter and on a property of its own.</summary>
public sealed record ProbeToolQueryTakingTheActorFromTheCaller(
    string Text,
    [ActingPerson] ProbePersonId By) : IQuery<Result<string, ApiError>>
{
    [ActingPerson]
    public required ProbePersonId RequestedBy { get; init; }
}
