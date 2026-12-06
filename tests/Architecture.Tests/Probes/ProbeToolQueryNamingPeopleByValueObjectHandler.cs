using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the rule names in the [ChosenPerson] it suggests for each person the query names by a value object or a collection.</summary>
public sealed class ProbeToolQueryNamingPeopleByValueObjectHandler : IQueryHandler<ProbeToolQueryNamingPeopleByValueObject, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryNamingPeopleByValueObject query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
