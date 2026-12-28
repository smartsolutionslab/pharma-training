using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

/// <summary>A certificate's identity, minted by Certification when it issues one: a time-ordered Guid v7. An empty Guid is never one.</summary>
public sealed record CertificateIdentifier : IValueObject<Guid>
{
    private CertificateIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CertificateIdentifier New() => new(Guid.CreateVersion7());

    public static CertificateIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CertificateIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out CertificateIdentifier? id)
    {
        id = value == Guid.Empty ? null : new CertificateIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out CertificateIdentifier? result) =>
        ValueParsing.TryParse<Guid, CertificateIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
