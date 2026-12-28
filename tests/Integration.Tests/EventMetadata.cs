namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>The metadata of an integration event as its publisher sends it: the event's id and when it happened.</summary>
internal sealed record EventMetadata(
    Guid EventIdentifier,
    DateTimeOffset OccurredAt);
