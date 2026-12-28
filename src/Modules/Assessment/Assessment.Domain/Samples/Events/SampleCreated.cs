using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples.Events;

/// <summary>
/// A sample was created with this name. Kept, with the aggregate's <c>Apply</c>, only so the events already stored stay
/// readable (#507's review, docs/adr/0055): a stored event is never edited or removed.
/// </summary>
public sealed record SampleCreated(
    SampleIdentifier Id,
    SampleName Name) : IDomainEvent;
