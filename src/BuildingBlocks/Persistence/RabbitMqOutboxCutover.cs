namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>Placeholder; see the test of #532's cutover.</summary>
public static class RabbitMqOutboxCutover
{
    public static Task<int> RetargetAsync(string administrator, CancellationToken cancellationToken)
    {
        Ensure.That(administrator, nameof(administrator)).IsNotNullOrWhiteSpace();
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(0);
    }
}
