using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>A course version's identity, as Editorial minted it. An empty Guid is never one, as Catalog's consumers refused it; nothing stricter, since a stored row is read back through it.</summary>
public sealed record CourseVersionIdentifier : IValueObject<Guid>
{
    private CourseVersionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseVersionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseVersionIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out CourseVersionIdentifier? identifier)
    {
        identifier = value == Guid.Empty ? null : new CourseVersionIdentifier(value);
        return identifier is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out CourseVersionIdentifier? result) =>
        ValueParsing.TryParse<Guid, CourseVersionIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
