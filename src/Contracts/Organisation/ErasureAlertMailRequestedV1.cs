namespace SmartSolutionsLab.PharmaTraining.Contracts.Organisation;

/// <summary>
/// One support account requested more erasures within the window than the threshold allows without notice (#514), and
/// the owner is due to be alerted. Organisation's own work item: its own consumer logs a warning and mails the owner. It
/// never leaves the Organisation service (a module of the host consumes it, so Wolverine routes it to the host's durable
/// local queue and never to the broker). It carries the erasure's and the support account's ids, the count and the
/// window, never an erased person's id, name or address.
/// </summary>
public sealed record ErasureAlertMailRequestedV1(
    Guid ErasureId,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    int Count,
    TimeSpan Window) : IntegrationEvent;
