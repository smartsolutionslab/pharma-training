using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query about a learner the caller chooses, sent by an endpoint whose route names it <c>learnerID</c>.</summary>
public sealed record ProbeChosenFromAnUpperCaseId([ChosenPerson("ProbeChosenFromAnUpperCaseIdHandler checks the caller may ask about the learner")] ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
