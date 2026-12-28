namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>A certificate's identity, as Certification issued it. An empty Guid is never one.</summary>
public sealed record CertificateIdentifier : IValueObject<Guid>
{
    private CertificateIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CertificateIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CertificateIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
