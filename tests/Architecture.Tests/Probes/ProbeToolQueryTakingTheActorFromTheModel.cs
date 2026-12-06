using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query whose acting people are not marked: the model would choose who asks and who approved. Its SortBy
/// names no one and is the model's to choose.
/// </summary>
public sealed record ProbeToolQueryTakingTheActorFromTheModel(
    ProbePersonId By,
    ProbePersonId ApprovedBy,
    string SortBy) : IQuery<Result<string, ApiError>>;
