using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The handler the nested learner's [ChosenPerson] reason names, which would check the caller may ask about the learner.</summary>
public sealed class ProbeChosenInANestedRecordFromTheRouteHandler : IQueryHandler<ProbeChosenInANestedRecordFromTheRoute, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeChosenInANestedRecordFromTheRoute query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
