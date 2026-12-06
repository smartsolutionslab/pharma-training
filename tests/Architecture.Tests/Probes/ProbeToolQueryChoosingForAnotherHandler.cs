using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query whose learner is marked as one the model may choose, with a reason that names a handler other than
/// the request's own: the reason says nothing about what the handler that runs checks.
/// </summary>
public sealed record ProbeToolQueryChoosingForAnotherHandler([ChosenPerson("SomeOtherHandler checks the learner")] ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
