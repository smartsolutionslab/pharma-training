using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the probe's [ChosenPerson] reasons name.</summary>
public sealed class ProbeToolQueryMarkingEveryPersonHandler : IQueryHandler<ProbeToolQueryMarkingEveryPerson, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        ProbeToolQueryMarkingEveryPerson query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>("probe");
}
