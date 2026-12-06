using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query holding its caller as an optional person id not named By: the model would choose it.</summary>
public sealed record ProbeToolQueryWithAnOptionalCaller(Option<ProbePersonId> Caller) : IQuery<Result<string, ApiError>>;
