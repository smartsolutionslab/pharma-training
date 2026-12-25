using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class CountWordsHandler : IQueryHandler<CountWords, Result<int>>
{
    public Task<Result<int>> HandleAsync(
        CountWords query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var words = query.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (words == 0) return Task.FromResult<Result<int>>(new NothingToCount());

        return Task.FromResult<Result<int>>(words);
    }
}
