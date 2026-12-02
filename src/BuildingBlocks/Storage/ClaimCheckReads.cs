namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>Reads claim-checked documents into and from the module's own container (#547, docs/adr/0054).</summary>
public sealed class ClaimCheckReads : IClaimCheckReads
{
    private readonly IStoredBlobs storedBlobs;

    private readonly IBlobReads reads;

    private readonly IBlobCopies copies;

    private readonly TimeProvider time;

    public ClaimCheckReads(IStoredBlobs storedBlobs, IBlobReads reads, IBlobCopies copies, TimeProvider time)
    {
        Ensure.That(storedBlobs).IsNotNull();
        Ensure.That(reads).IsNotNull();
        Ensure.That(copies).IsNotNull();
        Ensure.That(time).IsNotNull();
        this.storedBlobs = storedBlobs;
        this.reads = reads;
        this.copies = copies;
        this.time = time;
    }

    public Task<ClaimCheckRead> ReadAsync(BlobUrl source, string sha256, BlobName copy, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
