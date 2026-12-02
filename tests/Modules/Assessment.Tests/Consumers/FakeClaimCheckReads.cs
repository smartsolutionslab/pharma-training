using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>
/// Assessment's claim-check reads in memory (#547, docs/adr/0054), behaving as the real one does: its own copy, once there, is
/// read whatever the source; without one, a source that expires within a minute answers <see cref="ClaimCheckExpired"/>
/// and is never asked; else the source's bytes are copied under the copy's name and read. Every read is recorded.
/// </summary>
internal sealed class FakeClaimCheckReads(TimeProvider time) : IClaimCheckReads
{
    private readonly TimeProvider time = time;

    private readonly Dictionary<Uri, byte[]> sources = [];

    /// <summary>The copies in the module's own container, by name.</summary>
    public Dictionary<BlobName, byte[]> Copies { get; } = [];

    /// <summary>Every read asked for, in order.</summary>
    public List<(BlobUrl Source, string Sha256, BlobName Copy)> Reads { get; } = [];

    /// <summary>How many times a source was copied.</summary>
    public int CopiesMade { get; private set; }

    /// <summary>Makes <paramref name="bytes"/> readable at <paramref name="url"/>, as Editorial's blob behind its read URL.</summary>
    public void Serve(
        Uri url,
        byte[] bytes) => sources[url] = bytes;

    public Task<ClaimCheckRead> ReadAsync(
        BlobUrl source,
        string sha256,
        BlobName copy,
        CancellationToken cancellationToken)
    {
        Reads.Add((source, sha256, copy));
        if (Copies.TryGetValue(copy, out var held)) return Task.FromResult<ClaimCheckRead>(new ClaimCheckContent(held));

        if (source.ExpiresAt <= time.GetUtcNow().AddMinutes(1))
        {
            return Task.FromResult<ClaimCheckRead>(new ClaimCheckExpired());
        }

        if (!sources.TryGetValue(source.Url, out var bytes))
        {
            throw new InvalidOperationException($"No blob is served at {source.Url}.");
        }

        Copies[copy] = bytes;
        CopiesMade++;
        return Task.FromResult<ClaimCheckRead>(new ClaimCheckContent(bytes));
    }
}
