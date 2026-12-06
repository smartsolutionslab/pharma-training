using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler the rule names in the [ChosenPerson] it suggests for the unmarked learner.</summary>
public sealed class ProbeToolQueryNamingALearnerHandler : IQueryHandler<ProbeToolQueryNamingALearner, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryNamingALearner query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
