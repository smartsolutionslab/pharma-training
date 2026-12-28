using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>The Learning session an examination belongs to, as Learning published it. An empty Guid is never one.</summary>
public sealed record LearningSessionIdentifier : IValueObject<Guid>
{
    private LearningSessionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static LearningSessionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new LearningSessionIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out LearningSessionIdentifier? id)
    {
        id = value == Guid.Empty ? null : new LearningSessionIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out LearningSessionIdentifier? result) =>
        ValueParsing.TryParse<Guid, LearningSessionIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
