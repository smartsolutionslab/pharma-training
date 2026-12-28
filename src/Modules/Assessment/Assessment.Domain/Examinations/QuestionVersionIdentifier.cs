using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>A question of a published test definition; Editorial's question id belongs to one version. An empty Guid is never one.</summary>
public sealed record QuestionVersionIdentifier : IValueObject<Guid>
{
    private QuestionVersionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static QuestionVersionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new QuestionVersionIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out QuestionVersionIdentifier? id)
    {
        id = value == Guid.Empty ? null : new QuestionVersionIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out QuestionVersionIdentifier? result) =>
        ValueParsing.TryParse<Guid, QuestionVersionIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
