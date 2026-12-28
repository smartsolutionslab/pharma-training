using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples;

/// <summary>
/// A sample's name, 1 to <see cref="MaxLength"/> characters and not blank: a value object with rules of its own,
/// kept only so the stored <c>sample_created</c> events stay readable (docs/adr/0055): never delete it while such events
/// may be stored. <see cref="From"/> guards a value the code already trusts; <see cref="TryFrom"/> checks a
/// caller's, so a bad one is the caller's mistake rather than an exception.
/// </summary>
public sealed record SampleName : IValueObject<string>
{
    public const int MaxLength = 100;

    private SampleName(string value) => Value = value;

    public string Value { get; }

    public static SampleName From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace().HasMaxLength(MaxLength);
        return new SampleName(value);
    }

    public static bool TryFrom(
        string? value,
        [NotNullWhen(true)] out SampleName? name)
    {
        name = string.IsNullOrWhiteSpace(value) || value.Length > MaxLength ? null : new SampleName(value);
        return name is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out SampleName? result) =>
        ValueParsing.TryParse<string, SampleName>(value, provider, TryFrom, out result);

    public override string ToString() => Value;
}
