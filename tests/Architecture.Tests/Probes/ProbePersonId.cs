namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A person's identity as a module's is: a value object over a Guid.</summary>
public sealed record ProbePersonId : IValueObject<Guid>
{
    private ProbePersonId(Guid value) => Value = value;

    public Guid Value { get; }

    public static ProbePersonId From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();

        return new ProbePersonId(value);
    }
}
