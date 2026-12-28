namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>The most certificates one read answers, at least one.</summary>
public sealed record CertificateLimit : IValueObject<int>
{
    private CertificateLimit(int value) => Value = value;

    public int Value { get; }

    public static CertificateLimit From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new CertificateLimit(value);
    }
}
