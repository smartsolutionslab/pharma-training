using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query that marks who acts as a person the model may choose, with a reason naming its handler all the same:
/// [ChosenPerson] does not excuse a By.
/// </summary>
public sealed record ProbeToolQueryChoosingWhoActs(
    [ChosenPerson("ProbeToolQueryChoosingWhoActsHandler checks the caller may act as whoever the model names")] Guid By,
    [ChosenPerson("ProbeToolQueryChoosingWhoActsHandler checks the caller may act as the approver the model names")] ProbePersonId ApprovedBy) : IQuery<Result<string, ApiError>>;
