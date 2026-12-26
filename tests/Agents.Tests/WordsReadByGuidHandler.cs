using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed class WordsReadByGuidHandler : IQueryHandler<WordsReadByGuid, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        WordsReadByGuid query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        return Task.FromResult<Result<string>>($"{query.ReadBy} read {query.Text}");
    }
}
