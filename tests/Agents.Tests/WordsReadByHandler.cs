using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class WordsReadByHandler : IQueryHandler<WordsReadBy, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        WordsReadBy query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return Task.FromResult<Result<string, ApiError>>(Success($"{query.ReadBy.Value} read {query.Text}"));
    }
}
