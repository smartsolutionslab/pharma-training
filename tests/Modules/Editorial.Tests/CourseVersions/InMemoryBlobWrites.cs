using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// The module's container in memory, written create-only as AzureBlobWrites writes it: the first bytes under a name stay,
/// and a later write to it is <see cref="BlobWriteOutcome.AlreadyThere"/>. Keeps every write it was asked for, and what
/// each answered.
/// </summary>
internal sealed class InMemoryBlobWrites : IBlobWrites
{
    public Dictionary<BlobName, (byte[] Content, string ContentType)> Blobs { get; } = [];

    public List<(BlobName Name, byte[] Content, string ContentType, BlobWriteOutcome Outcome)> Writes { get; } = [];

    public Task<BlobWriteOutcome> CreateAsync(BlobName name, BinaryData content, string contentType, CancellationToken cancellationToken)
    {
        var bytes = content.ToArray();
        var outcome = Blobs.ContainsKey(name) ? BlobWriteOutcome.AlreadyThere : BlobWriteOutcome.Created;
        if (outcome == BlobWriteOutcome.Created)
        {
            Blobs[name] = (bytes, contentType);
        }

        Writes.Add((name, bytes, contentType, outcome));
        return Task.FromResult(outcome);
    }
}
