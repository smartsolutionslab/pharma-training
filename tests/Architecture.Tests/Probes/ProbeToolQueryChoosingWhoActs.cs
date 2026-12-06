using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query that marks who acts as a person the model may choose: [ChosenPerson] does not excuse a By.</summary>
public sealed record ProbeToolQueryChoosingWhoActs(
    [ChosenPerson] Guid By,
    [ChosenPerson] ProbePersonId ApprovedBy) : IQuery<Result<string, ApiError>>;
