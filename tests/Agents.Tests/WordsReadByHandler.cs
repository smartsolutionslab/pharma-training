using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class WordsReadByHandler : IQueryHandler<WordsReadBy, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        WordsReadBy query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return Task.FromResult<Result<string>>($"{query.ReadBy.Value} read {query.Text}");
    }
}
