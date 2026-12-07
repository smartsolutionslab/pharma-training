using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>Answers the count of the words it is sent, and keeps every command it was sent, so a test sees each one.</summary>
public sealed class RecordWordsHandler : ICommandHandler<RecordWords, Result<int, ApiError>>
{
    private readonly List<RecordWords> received = [];

    public IReadOnlyList<RecordWords> Received => received;

    public Task<Result<int, ApiError>> HandleAsync(
        RecordWords command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        received.Add(command);
        return Task.FromResult<Result<int, ApiError>>(Success(command.Text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries).Length));
    }
}
