using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A course version's identity. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record CourseVersionIdentifier : IValueObject<Guid>
{
    private CourseVersionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseVersionIdentifier New() => new(Guid.CreateVersion7());

    public static CourseVersionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseVersionIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out CourseVersionIdentifier? id)
    {
        id = value == Guid.Empty ? null : new CourseVersionIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out CourseVersionIdentifier? result) =>
        ValueParsing.TryParse<Guid, CourseVersionIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
