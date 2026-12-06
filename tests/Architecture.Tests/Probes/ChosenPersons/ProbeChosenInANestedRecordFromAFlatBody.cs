using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query whose chosen learner sits in its assignment, sent by an endpoint that builds the assignment from a flat body's learner.</summary>
public sealed record ProbeChosenInANestedRecordFromAFlatBody(ProbeAssignmentFromAFlatBody Assignment) : IQuery<Result<string, ApiError>>;
