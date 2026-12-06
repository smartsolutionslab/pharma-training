using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query about a learner the caller chooses, sent by an endpoint that takes the learner from its body.</summary>
public sealed record ProbeChosenFromTheBody([ChosenPerson("ProbeChosenFromTheBodyHandler checks the caller may ask about the learner")] ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
