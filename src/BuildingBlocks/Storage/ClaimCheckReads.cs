using System.Security.Cryptography;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>Reads claim-checked documents into and from the module's own container (#547, docs/adr/0054).</summary>
public sealed class ClaimCheckReads : IClaimCheckReads
{
    /// <summary>A source with no more time left than this is not copied: the copy might start after it expired.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    private readonly IStoredBlobs storedBlobs;

    private readonly IBlobReads reads;

    private readonly IBlobCopies copies;

    private readonly TimeProvider time;

    public ClaimCheckReads(
        IStoredBlobs storedBlobs,
        IBlobReads reads,
        IBlobCopies copies,
        TimeProvider time)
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

    public async Task<ClaimCheckRead> ReadAsync(
        BlobUrl source,
        string sha256,
        BlobName copy,
        CancellationToken cancellationToken)
    {
        Ensure.That(source).IsNotNull();
        Ensure.That(sha256).IsNotNullOrWhiteSpace();
        Ensure.That(copy).IsNotNull();

        var own = await storedBlobs.FindAsync(copy, cancellationToken);
        if (!own.HasValue)
        {
            if (source.ExpiresAt <= time.GetUtcNow() + Margin) return new ClaimCheckExpired();

            await copies.CopyFromAsync(source, copy, cancellationToken);
        }

        var bytes = await ReadAllAsync(copy, cancellationToken);
        var actual = Convert.ToHexStringLower(SHA256.HashData(bytes.Span));
        if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new ClaimCheckMismatchException(
                $"The copy '{copy.Value}' has the SHA-256 {actual}, not {sha256} as its claim check names; the copy is create-only, so a retry reads the same bytes.");
        }

        return new ClaimCheckContent(bytes);
    }

    private async Task<ReadOnlyMemory<byte>> ReadAllAsync(
        BlobName name,
        CancellationToken cancellationToken)
    {
        await using var stream = await reads.OpenReadAsync(name, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}
