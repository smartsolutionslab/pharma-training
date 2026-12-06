using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query about a learner marked as chosen, sent by an endpoint that reads the learner from a header.</summary>
public sealed record ProbeChosenFromAHeader([ChosenPerson("ProbeChosenFromAHeaderHandler checks the caller may ask about the learner")] ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
