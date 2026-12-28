namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

/// <summary>A test attempt's identity, as Assessment minted it. An empty Guid is never one.</summary>
public sealed record AttemptIdentifier : IValueObject<Guid>
{
    private AttemptIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static AttemptIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new AttemptIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
