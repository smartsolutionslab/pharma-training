using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query whose chosen learner sits in a record it holds, sent by an endpoint that has no learner but the caller's token.</summary>
public sealed record ProbeChosenInANestedRecordFromTheToken(ProbeAssignmentFromToken Assignment) : IQuery<Result<string, ApiError>>;
