using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples;

/// <summary>
/// The sample aggregate fabric add-module generated, kept only so the <c>sample_created</c> events already stored stay
/// readable (#507's review): the module is event-sourced, and a stored event is never removed (AGENTS.md). Nothing
/// creates, lists or reads a sample any more: no endpoint, handler, store, projection or table is left (docs/adr/0055).
/// </summary>
public sealed class Sample : EventSourcedAggregate<SampleIdentifier>
{
    // Filled by the sample's first event, which loading replays before anything reads it.
    [AllowNull]
    private SampleName name;

    // Only loading creates an empty sample, which its first event fills.
    private Sample()
    {
    }

    public SampleName Name => name;

    /// <summary>A new sample: what happened is raised as <see cref="SampleCreated"/> and applied by <see cref="Apply"/>.</summary>
    public static Sample Create(
        SampleIdentifier id,
        SampleName name)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(name).IsNotNull();

        var sample = new Sample();
        sample.Raise(new SampleCreated(id, name));
        return sample;
    }

    private void Apply(SampleCreated created)
    {
        Id = created.Id;
        name = created.Name;
    }
}
