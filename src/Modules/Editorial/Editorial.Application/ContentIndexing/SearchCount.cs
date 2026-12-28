using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>How many passages a search of published course content asks for (#616 D8): 1 to <see cref="Maximum"/>.</summary>
public sealed record SearchCount : IValueObject<int>
{
    public const int Minimum = 1;
    public const int Maximum = 8;

    private SearchCount(int value) => Value = value;

    public int Value { get; }

    public static SearchCount From(int value)
    {
        Ensure.That(value).InRange(Minimum, Maximum);
        return new SearchCount(value);
    }

    /// <summary>Succeeds exactly when <see cref="From"/> would.</summary>
    public static bool TryFrom(
        int value,
        [NotNullWhen(true)] out SearchCount? result)
    {
        result = value is >= Minimum and <= Maximum ? new SearchCount(value) : null;
        return result is not null;
    }
}
