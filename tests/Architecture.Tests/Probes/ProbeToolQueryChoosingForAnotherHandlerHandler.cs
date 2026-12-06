using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The request's handler, which the learner's [ChosenPerson] reason does not name.</summary>
public sealed class ProbeToolQueryChoosingForAnotherHandlerHandler : IQueryHandler<ProbeToolQueryChoosingForAnotherHandler, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryChoosingForAnotherHandler query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
