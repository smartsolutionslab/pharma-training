using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The request's handler, which the learner's [ChosenPerson] reason does not name.</summary>
public sealed class ProbeToolQueryChoosingForAnotherHandlerHandler : IQueryHandler<ProbeToolQueryChoosingForAnotherHandler, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        ProbeToolQueryChoosingForAnotherHandler query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>("probe");
}
