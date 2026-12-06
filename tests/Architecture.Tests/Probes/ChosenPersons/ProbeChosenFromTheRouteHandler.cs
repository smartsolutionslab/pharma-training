using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The handler the learner's [ChosenPerson] reason names, which would check the caller may ask about the learner.</summary>
public sealed class ProbeChosenFromTheRouteHandler : IQueryHandler<ProbeChosenFromTheRoute, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeChosenFromTheRoute query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
