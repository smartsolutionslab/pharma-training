using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the colleague's [ChosenPerson] reason names, which would check the caller may ask about the colleague.</summary>
public sealed class ProbeToolQueryTakingTheActorFromTheCallerHandler : IQueryHandler<ProbeToolQueryTakingTheActorFromTheCaller, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryTakingTheActorFromTheCaller query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
