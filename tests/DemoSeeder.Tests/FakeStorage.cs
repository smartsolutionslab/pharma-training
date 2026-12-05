using System.Net;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// The blob storage Editorial's upload URLs point at (docs/adr/0002): a <c>Create</c>-only SAS per blob name, at a
/// loopback origin by default as Azurite's is locally. A PUT is accepted once per issued name, as a block blob of the
/// issued content type within the issued size, and without <c>Content-Disposition</c> or <c>Content-Encoding</c>; a name
/// that was never issued, or a second PUT, is refused. The SAS's signature is <see cref="Signature"/>, so a test can tell
/// whether an upload URL reached the output.
/// </summary>
public sealed class FakeStorage
{
    /// <summary>The <c>sig</c> of every upload URL: a credential, never to be printed.</summary>
    public const string Signature = "sas-signature-of-the-fake-upload";

    private const string Container = "/devstoreaccount1/blobs/";

    private readonly Dictionary<string, Issued> issued = [with(StringComparer.Ordinal)];

    private readonly Dictionary<string, StoredBlob> blobs = [with(StringComparer.Ordinal)];

    /// <summary>Where the upload URLs point: loopback by default; a test moves it to check the seeder's guard.</summary>
    public Uri Origin { get; set; } = new("http://127.0.0.1:10000");

    /// <summary>The status the next PUT is refused with, once, storing nothing; null accepts it as usual.</summary>
    public HttpStatusCode? RefuseNextPut { get; set; }

    /// <summary>Every stored blob by name.</summary>
    public IReadOnlyDictionary<string, StoredBlob> Blobs => blobs;

    /// <summary>Whether a blob was uploaded under the name with the content type.</summary>
    public bool Holds(
        string? blobName,
        string contentType) =>
        blobName is not null && blobs.TryGetValue(blobName, out var blob) && blob.ContentType == contentType;

    /// <summary>A short-lived upload URL for the name, as Editorial signs one.</summary>
    internal Uri Issue(
        string blobName,
        string contentType,
        long maxBytes)
    {
        issued[blobName] = new Issued(contentType, maxBytes);
        return new Uri($"{Origin.ToString().TrimEnd('/')}{Container}{blobName}?sv=2025-01-05&sp=c&se=2026-12-31T00%3A00%3A00Z&sr=b&sig={Signature}");
    }

    /// <summary>A read URL for a stored blob, as Editorial's detail answers a thumbnail's.</summary>
    internal Uri ReadUrl(string blobName) => new($"{Origin.ToString().TrimEnd('/')}{Container}{blobName}?sv=2025-01-05&sp=r&sr=b&sig=read-signature");

    internal HttpResponseMessage Handle(
        HttpRequestMessage request,
        ReadOnlyMemory<byte> content)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        if (request.Method != HttpMethod.Put || !path.StartsWith(Container, StringComparison.Ordinal))
        {
            return FakeResponses.Unscripted(request);
        }

        var blobName = Uri.UnescapeDataString(path[Container.Length..]);
        if (!issued.TryGetValue(
            blobName,
            out var sas) || !(request.RequestUri?.Query ?? string.Empty).Contains(
                $"sig={Signature}",
                StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        }

        if (RefuseNextPut is { } refusal)
        {
            RefuseNextPut = null;
            return new HttpResponseMessage(refusal);
        }

        if (blobs.ContainsKey(blobName))
        {
            // The SAS allows Create alone: a blob is never overwritten.
            return new HttpResponseMessage(HttpStatusCode.Conflict);
        }

        var blobType = request.Headers.TryGetValues("x-ms-blob-type", out var types) ? string.Join(",", types) : null;
        var contentType = request.Content?.Headers.ContentType?.MediaType;
        if (blobType != "BlockBlob" || contentType != sas.ContentType
            || request.Content?.Headers.ContentDisposition is not null || request.Content?.Headers.ContentEncoding.Count > 0)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        if (content.Length > sas.MaxBytes) return new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge);

        blobs[blobName] = new StoredBlob(contentType, content.ToArray());
        return new HttpResponseMessage(HttpStatusCode.Created);
    }

    /// <summary>A blob as it was uploaded: its content type and its bytes.</summary>
    public sealed record StoredBlob(
        string ContentType,
        IReadOnlyList<byte> Content);

    private sealed record Issued(
        string ContentType,
        long MaxBytes);
}
