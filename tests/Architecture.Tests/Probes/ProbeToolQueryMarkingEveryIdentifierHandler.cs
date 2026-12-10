using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the probe's [ChosenPerson] reason names.</summary>
public sealed class ProbeToolQueryMarkingEveryIdentifierHandler
    : IQueryHandler<ProbeToolQueryMarkingEveryIdentifier, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryMarkingEveryIdentifier query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
