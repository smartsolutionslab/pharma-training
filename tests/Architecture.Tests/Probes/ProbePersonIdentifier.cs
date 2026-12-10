namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A person's identity named as D12 names identity types (#721): a value object over a Guid, …Identifier.</summary>
public sealed record ProbePersonIdentifier : IValueObject<Guid>
{
    private ProbePersonIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static ProbePersonIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();

        return new ProbePersonIdentifier(value);
    }
}
