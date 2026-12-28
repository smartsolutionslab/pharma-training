namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

/// <summary>A pharmacy's identity, as Organisation minted it. An empty Guid is never one.</summary>
public sealed record PharmacyIdentifier : IValueObject<Guid>
{
    private PharmacyIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static PharmacyIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new PharmacyIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
