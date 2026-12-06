using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query holding its learner as a raw Guid, as some of a module's queries hold the caller: the model would choose it.</summary>
public sealed record ProbeToolQueryHoldingTheLearnersGuid(Guid Learner) : IQuery<Result<string, ApiError>>;
