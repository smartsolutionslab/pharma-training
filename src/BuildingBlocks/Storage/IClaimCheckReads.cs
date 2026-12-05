namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>
/// Reads a document another module released by claim check (#547, docs/adr/0054): from the module's own copy once it has
/// one, else by copying the source into it while the source's read URL is still usable, checking the bytes' SHA-256.
/// </summary>
public interface IClaimCheckReads
{
    /// <summary>
    /// The bytes of <paramref name="copy"/> in the module's own container, copied from <paramref name="source"/> first when
    /// it is not there yet; <see cref="ClaimCheckExpired"/> when it is not there and <paramref name="source"/> expires within
    /// a minute. Bytes whose SHA-256 is not <paramref name="sha256"/> throw <see cref="ClaimCheckMismatchException"/>.
    /// </summary>
    Task<ClaimCheckRead> ReadAsync(
        BlobUrl source,
        string sha256,
        BlobName copy,
        CancellationToken cancellationToken);
}
