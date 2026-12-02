using System.Net;
using System.Security.Cryptography;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// The stock media of a run (docs/adr/0054): each item is downloaded once, when a course first needs it uploaded, and kept
/// for the rest of the run. A download carries no credential, follows no redirect and is sent once; anything but a 200 whose
/// length and sha256 are the manifest's stops the run, naming the item and never its URL, so only the bytes whose licence
/// was checked are uploaded. With <c>DemoSeeder:MediaMirror</c> (tests alone) every item is fetched from
/// <c>{mirror}/{id}</c> instead, and its bytes are taken as they are.
/// </summary>
internal sealed class MediaLibrary(HttpClient http, Uri? mirror)
{
    private readonly Dictionary<string, byte[]> downloaded = [with(StringComparer.Ordinal)];

    public async Task<byte[]> GetAsync(DemoMedia item, CancellationToken cancellationToken)
    {
        if (downloaded.TryGetValue(item.Id, out var kept))
        {
            return kept;
        }

        var address = mirror is null
            ? new Uri(item.Download ?? throw new SeedingException($"The media item {item.Id} has no download."))
            : new Uri($"{mirror.ToString().TrimEnd('/')}/{Uri.EscapeDataString(item.Id)}");
        byte[] content;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new SeedingException($"Downloading the media item {item.Id} answered {(int)response.StatusCode}.");
            }

            content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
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

        if (mirror is null && !string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), item.Sha256, StringComparison.Ordinal))
        {
            throw new SeedingException($"The media item {item.Id} downloaded other bytes than the manifest's sha256; it is not uploaded.");
        }

        downloaded[item.Id] = content;
        return content;
    }
}
