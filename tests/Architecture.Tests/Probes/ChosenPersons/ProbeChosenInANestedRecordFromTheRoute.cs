using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query whose chosen learner sits in a record it holds, sent by an endpoint that takes the learner from its route.</summary>
public sealed record ProbeChosenInANestedRecordFromTheRoute(ProbeAssignmentFromRoute Assignment) : IQuery<Result<string, ApiError>>;
