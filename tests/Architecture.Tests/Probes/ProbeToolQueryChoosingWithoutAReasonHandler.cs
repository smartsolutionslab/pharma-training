using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler a reason would name, had the learner's [ChosenPerson] one.</summary>
public sealed class ProbeToolQueryChoosingWithoutAReasonHandler : IQueryHandler<ProbeToolQueryChoosingWithoutAReason, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryChoosingWithoutAReason query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
