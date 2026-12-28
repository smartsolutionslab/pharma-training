namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Another module's integration event, by the identifier its publisher gave it (<c>EventMetadata.EventIdentifier</c>): the same on every delivery. An empty Guid is never one.</summary>
public sealed record IntegrationEventIdentifier : IValueObject<Guid>
{
    private IntegrationEventIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static IntegrationEventIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new IntegrationEventIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
