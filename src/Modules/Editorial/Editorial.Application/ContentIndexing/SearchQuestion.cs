using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>What a search of published course content asks (#616 D8): 1 to <see cref="MaximumLength"/> characters, not blank.</summary>
public sealed record SearchQuestion : IValueObject<string>
{
    public const int MaximumLength = 1000;

    private SearchQuestion(string value) => Value = value;

    public string Value { get; }

    public static SearchQuestion From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace().HasMaxLength(MaximumLength);
        return new SearchQuestion(value);
    }

    /// <summary>Succeeds exactly when <see cref="From"/> would.</summary>
    public static bool TryFrom(
        string? value,
        [NotNullWhen(true)] out SearchQuestion? result)
    {
        result = string.IsNullOrWhiteSpace(value) || value.Length > MaximumLength ? null : new SearchQuestion(value);
        return result is not null;
    }
}
