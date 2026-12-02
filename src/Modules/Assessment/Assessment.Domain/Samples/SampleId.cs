using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples;

/// <summary>
/// A sample's identity and the id of its event stream, kept only so the stored <c>sample_created</c> events stay readable
/// (docs/adr/0055): never delete it while such events may be stored. A new one is a time-ordered Guid v7; an empty Guid
/// is never one.
/// </summary>
public sealed record SampleId : IValueObject<Guid>, IAggregateId
{
    private SampleId(Guid value) => Value = value;

    public Guid Value { get; }

    public static SampleId New() => new(Guid.CreateVersion7());

    public static SampleId From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new SampleId(value);
    }

    public override string ToString() => Value.ToString();
}
