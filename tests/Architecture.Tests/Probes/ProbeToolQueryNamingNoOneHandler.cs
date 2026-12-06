using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler of the query that names no one.</summary>
public sealed class ProbeToolQueryNamingNoOneHandler : IQueryHandler<ProbeToolQueryNamingNoOne, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeToolQueryNamingNoOne query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}
