using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query that holds another of itself, whose acting person the model would choose.</summary>
public sealed record ProbeToolQueryHoldingItself(
    [ActingPerson] Guid By,
    ProbeToolQueryHoldingItself? Earlier) : IQuery<Result<string, ApiError>>;
