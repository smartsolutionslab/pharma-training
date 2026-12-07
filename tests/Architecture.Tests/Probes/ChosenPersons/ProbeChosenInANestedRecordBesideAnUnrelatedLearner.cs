using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>A query whose chosen learner sits in its assignment, sent by an endpoint whose body holds a learner elsewhere only.</summary>
public sealed record ProbeChosenInANestedRecordBesideAnUnrelatedLearner(ProbeAssignmentBesideAnUnrelatedLearner Assignment) : IQuery<Result<string, ApiError>>;
