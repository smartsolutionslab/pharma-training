using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A chapter's identity within its course version. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record ChapterIdentifier : IValueObject<Guid>
{
    private ChapterIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static ChapterIdentifier New() => new(Guid.CreateVersion7());

    public static ChapterIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new ChapterIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out ChapterIdentifier? id)
    {
        id = value == Guid.Empty ? null : new ChapterIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out ChapterIdentifier? result) =>
        ValueParsing.TryParse<Guid, ChapterIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
