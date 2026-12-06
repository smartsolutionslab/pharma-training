using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query about "my" assignments whose person is neither bound from the caller nor marked as one the model may
/// choose (as ListMyAssignments' Learner is): the model would pick whose assignments it reads.
/// </summary>
public sealed record ProbeToolQueryNamingALearner(ProbePersonId Learner) : IQuery<Result<string, ApiError>>;
