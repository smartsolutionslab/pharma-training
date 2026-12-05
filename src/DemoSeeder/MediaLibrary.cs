using System.Net;
using System.Security.Cryptography;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// The stock media of a run (docs/adr/0056): each item is downloaded once, when a course first needs it uploaded, and kept
/// for the rest of the run. A download carries no credential, follows no redirect and is sent once; anything but a 200 whose
/// length and sha256 are the manifest's stops the run, naming the item and never its URL, so only the bytes whose licence
/// was checked are uploaded. With <c>DemoSeeder:MediaMirror</c> (tests alone) every item is fetched from
/// <c>{mirror}/{id}</c> instead, and its bytes are taken as they are.
/// </summary>
internal sealed class MediaLibrary(
    HttpClient http,
    Uri? mirror,
    TimeProvider time)
{
    /// <summary>
    /// How long one download may take, headers and body together, on the seeder's clock: HttpClient's own 100 seconds,
    /// which cover only the headers once the body is read as a stream (review of #574).
    /// </summary>
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(100);

    private readonly Dictionary<string, byte[]> downloaded = [with(StringComparer.Ordinal)];

    public async Task<byte[]> GetAsync(
        DemoMedia item,
        CancellationToken cancellationToken)
    {
        if (downloaded.TryGetValue(item.Id, out var kept)) return kept;

        var address = mirror is null
            ? new Uri(item.Download ?? throw new SeedingException($"The media item {item.Id} has no download."))
            : new Uri($"{mirror.ToString().TrimEnd('/')}/{Uri.EscapeDataString(item.Id)}");
        byte[] content;
        using var deadline = new CancellationTokenSource(DownloadTimeout, time);
        using var download = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            using var response = await http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                download.Token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new SeedingException($"Downloading the media item {item.Id} answered {(int)response.StatusCode}.");
            }

            content = await ReadBoundedAsync(item, response.Content, download.Token);
        }
        catch (HttpRequestException failure)
        {
            throw new SeedingException($"Downloading the media item {item.Id} did not reach its server ({failure.HttpRequestError}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SeedingException($"Downloading the media item {item.Id} timed out.");
        }

        if (mirror is null && content.LongLength != item.Bytes)
        {
            throw new SeedingException($"The media item {item.Id} downloaded {content.LongLength} bytes, not the manifest's {item.Bytes}; it is not uploaded.");
        }

        if (mirror is null && !string.Equals(
            Convert.ToHexStringLower(SHA256.HashData(content)),
            item.Sha256,
            StringComparison.Ordinal))
        {
            throw new SeedingException($"The media item {item.Id} downloaded other bytes than the manifest's sha256; it is not uploaded.");
        }

        downloaded[item.Id] = content;
        return content;
    }

    /// <summary>
    /// The most bytes an item may have: its kind's limit (16,000,000 for a video, 2 MiB for an image, docs/adr/0056), also
    /// for a mirror's bytes, which are not checked against the manifest.
    /// </summary>
    private static long MostBytesOf(DemoMedia item) =>
        item.Kind == DemoMediaKind.Video ? DemoMediaManifest.MostVideoBytes : DemoMediaManifest.MostImageBytes;

    /// <summary>
    /// Reads the answer only up to the item's limit (review of #574): a declared or actual length above it stops the run
    /// before more is read, so an unexpectedly large answer never fills the seeder's memory.
    /// </summary>
    private static async Task<byte[]> ReadBoundedAsync(
        DemoMedia item,
        HttpContent body,
        CancellationToken cancellationToken)
    {
        var most = MostBytesOf(item);
        if (body.Headers.ContentLength > most)
        {
            throw new SeedingException($"The media item {item.Id} has more than {most} bytes; it is not uploaded.");
        }

        await using var stream = await body.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > most)
            {
                throw new SeedingException($"The media item {item.Id} has more than {most} bytes; it is not uploaded.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
