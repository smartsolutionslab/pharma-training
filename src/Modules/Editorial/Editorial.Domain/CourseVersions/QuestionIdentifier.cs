using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A test question's identity within its course version. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record QuestionIdentifier : IValueObject<Guid>
{
    private QuestionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static QuestionIdentifier New() => new(Guid.CreateVersion7());

    public static QuestionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new QuestionIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out QuestionIdentifier? id)
    {
        id = value == Guid.Empty ? null : new QuestionIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out QuestionIdentifier? result) =>
        ValueParsing.TryParse<Guid, QuestionIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
