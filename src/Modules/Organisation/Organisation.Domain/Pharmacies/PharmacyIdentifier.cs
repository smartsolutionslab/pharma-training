using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>A pharmacy's identity. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record PharmacyIdentifier : IValueObject<Guid>
{
    private PharmacyIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static PharmacyIdentifier New() => new(Guid.CreateVersion7());

    public static PharmacyIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new PharmacyIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out PharmacyIdentifier? id)
    {
        id = value == Guid.Empty ? null : new PharmacyIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out PharmacyIdentifier? result) =>
        ValueParsing.TryParse<Guid, PharmacyIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
