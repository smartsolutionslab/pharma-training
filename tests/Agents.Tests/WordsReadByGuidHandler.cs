using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class WordsReadByGuidHandler : IQueryHandler<WordsReadByGuid, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        WordsReadByGuid query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return Task.FromResult<Result<string, ApiError>>(Success($"{query.ReadBy} read {query.Text}"));
    }
}
