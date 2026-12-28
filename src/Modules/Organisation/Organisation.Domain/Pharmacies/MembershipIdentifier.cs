using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>A membership's identity. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record MembershipIdentifier : IValueObject<Guid>
{
    private MembershipIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static MembershipIdentifier New() => new(Guid.CreateVersion7());

    public static MembershipIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new MembershipIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out MembershipIdentifier? id)
    {
        id = value == Guid.Empty ? null : new MembershipIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out MembershipIdentifier? result) =>
        ValueParsing.TryParse<Guid, MembershipIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
