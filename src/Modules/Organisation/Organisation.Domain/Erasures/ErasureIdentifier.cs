using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>Identifies one erasure request; the erasure log holds it, never the person's name or address.</summary>
public sealed record ErasureIdentifier : IValueObject<Guid>
{
    private ErasureIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static ErasureIdentifier New() => new(Guid.CreateVersion7());

    public static ErasureIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new ErasureIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out ErasureIdentifier? id)
    {
        id = value == Guid.Empty ? null : new ErasureIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out ErasureIdentifier? result) =>
        ValueParsing.TryParse<Guid, ErasureIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
