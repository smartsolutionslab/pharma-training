using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples;

/// <summary>
/// A sample's identity and the id of its event stream, kept only so the stored <c>sample_created</c> events stay readable
/// (docs/adr/0055): never delete it while such events may be stored. A new one is a time-ordered Guid v7; an empty Guid
/// is never one.
/// </summary>
public sealed record SampleIdentifier : IValueObject<Guid>, IAggregateIdentifier
{
    private SampleIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static SampleIdentifier New() => new(Guid.CreateVersion7());

    public static SampleIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new SampleIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out SampleIdentifier? id)
    {
        id = value == Guid.Empty ? null : new SampleIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out SampleIdentifier? result) =>
        ValueParsing.TryParse<Guid, SampleIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
