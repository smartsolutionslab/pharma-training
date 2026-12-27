using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class LongestWordHandler : IQueryHandler<LongestWord, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        LongestWord query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var atLeast = query.AtLeast ?? 0;
        var longest = query.Text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= atLeast).MaxBy(word => word.Length);
        return Task.FromResult<Result<string>>(longest is null ? new NothingToCount() : longest);
    }
}
