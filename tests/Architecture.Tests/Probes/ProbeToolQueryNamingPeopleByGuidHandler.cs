using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the rule names in the [ChosenPerson] it suggests for each person the query names by a Guid.</summary>
public sealed class ProbeToolQueryNamingPeopleByGuidHandler : IQueryHandler<ProbeToolQueryNamingPeopleByGuid, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryNamingPeopleByGuid query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
