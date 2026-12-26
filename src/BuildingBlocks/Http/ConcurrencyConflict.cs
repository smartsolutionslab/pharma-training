using System.Net;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Http;

/// <summary>
/// PostgreSQL refused a write that lost to a concurrent one (a deadlock, a serialization failure or a lock timeout): the
/// host's generic <c>409</c>, for a write whose use case does not answer the lost race itself.
/// </summary>
public sealed record ConcurrencyConflict()
    : ApiError(
        "concurrency-conflict",
        "Another request changed the same data at the same time.",
        HttpStatusCode.Conflict);
