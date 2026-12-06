using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query whose learner is marked as one the model may choose, but whose reason is blank: nobody can tell which
/// handler checks what for the learner.
/// </summary>
public sealed record ProbeToolQueryChoosingWithoutAReason([ChosenPerson(" ")] ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
