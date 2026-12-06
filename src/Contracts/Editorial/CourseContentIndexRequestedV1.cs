namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// A course's published content changed (a version was published or retired, or the versions were republished) and its
/// passages must be indexed again (#616). Editorial's own work item: its own consumer makes the course's passages in the
/// index match what is published. It never leaves the Editorial service (a module of the host consumes it, so Wolverine
/// routes it to the host's durable local queue and never to the broker), so no other module can consume it. It carries
/// the course's id only (docs/adr/0026).
/// </summary>
public sealed record CourseContentIndexRequestedV1(Guid CourseId) : IntegrationEvent;
