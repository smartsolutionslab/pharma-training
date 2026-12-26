using SmartSolutionsLab.PharmaTraining.Contracts;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

/// <summary>
/// How a unit of work fills the metadata of an event it publishes. A service of the request's scope, which every
/// unit of work takes by constructor (ADR-0028); a project that fills its own metadata changes this one class.
/// </summary>
public sealed class IntegrationEventMetadata(TimeProvider time)
{
    /// <summary>
    /// The event with new metadata: a Guid v7 identifier and the current time. Called once per
    /// publish, before the event is saved, so every delivery of it carries the same metadata.
    /// </summary>
    public IntegrationEvent Fill(IntegrationEvent integrationEvent)
    {
        Ensure.That(integrationEvent).IsNotNull();

        return integrationEvent with { Metadata = new EventMetadata(Guid.CreateVersion7(), time.GetUtcNow()) };
    }
}
