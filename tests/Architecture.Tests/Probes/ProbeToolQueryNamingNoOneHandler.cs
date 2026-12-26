using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>The handler of the query that names no one.</summary>
public sealed class ProbeToolQueryNamingNoOneHandler : IQueryHandler<ProbeToolQueryNamingNoOne, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        ProbeToolQueryNamingNoOne query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>("probe");
}
