namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// The claim check for a document Editorial stored in its own container (#547, docs/adr/0054): its hash and a read URL on
/// it. No blob name travels; a consumer derives its own copy's name from the version and the hash.
/// </summary>
/// <param name="Sha256">The SHA-256 of the document's exact bytes as stored, 64 lower-case hex characters.</param>
/// <param name="ReadUrl">A read URL Editorial signed on its blob; a bearer credential until <paramref name="ExpiresAt"/>.</param>
/// <param name="ExpiresAt">When the storage service starts refusing <paramref name="ReadUrl"/>, at most 15 minutes after signing.</param>
public sealed record ContentReleaseV1(
    string Sha256,
    Uri ReadUrl,
    DateTimeOffset ExpiresAt);
