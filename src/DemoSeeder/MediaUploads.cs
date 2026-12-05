using System.Globalization;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// Uploads a course version's video or thumbnail as an editor's browser does (docs/adr/0002, 0051, 0056): asks Editorial
/// for an upload as the author, checks the upload URL it answers (a credential: loopback with the target Local, https with
/// Staging), then PUTs the item's bytes to it once, with <c>x-ms-blob-type: BlockBlob</c> and the issued content type and
/// nothing else. A refusal names the course and the item, never the URL. Answers the blob name the chapter or thumbnail
/// then names, and counts what it uploaded for the run's report.
/// </summary>
internal sealed class MediaUploads(
    EdgeClient edge,
    HttpClient http,
    MediaLibrary library,
    IReadOnlyList<DemoMedia> media,
    string author,
    bool staging)
{
    private readonly Dictionary<string, DemoMedia> items = media.ToDictionary(item => item.Id, StringComparer.Ordinal);

    private readonly HashSet<string> uploadedItems = [with(StringComparer.Ordinal)];

    private int files;

    private long bytes;

    /// <summary>The manifest's item the plan names, which must be of the kind.</summary>
    public DemoMedia Item(
        string id,
        DemoMediaKind kind) =>
        items.TryGetValue(
            id,
            out var item) && item.Kind == kind ? item : throw new SeedingException($"The plan names the {kind} {id}, which the media manifest does not hold.");

    /// <summary>Uploads a video chapter's clip; answers its blob name.</summary>
    public Task<string> VideoAsync(
        string versionId,
        string course,
        DemoMedia item,
        CancellationToken cancellationToken) =>
        UploadAsync(
            $"/editorial/course-versions/{versionId}/uploads",
            new JsonObject { ["kind"] = "Video" },
            course,
            item,
            cancellationToken);

    /// <summary>Uploads a thumbnail; answers its blob name.</summary>
    public Task<string> ThumbnailAsync(
        string versionId,
        string course,
        DemoMedia item,
        CancellationToken cancellationToken)
    {
        var type = item.ContentType switch
        {
            "image/jpeg" => "Jpeg",
            "image/png" => "Png",
            "image/webp" => "Webp",
            _ => throw new SeedingException($"The media item {item.Id} is no JPEG, PNG or WebP image."),
        };
        return UploadAsync(
            $"/editorial/course-versions/{versionId}/thumbnail-uploads",
            new JsonObject { ["type"] = type },
            course,
            item,
            cancellationToken);
    }

    /// <summary>The run's report line, or null when nothing was uploaded.</summary>
    public string? Report() => files == 0
        ? null
        : string.Create(
            CultureInfo.InvariantCulture,
            $"Demo data: uploaded {files} files ({bytes / 1_000_000.0:0.0} MB) from {uploadedItems.Count} media items.");

    private async Task<string> UploadAsync(
        string issuePath,
        JsonObject issueBody,
        string course,
        DemoMedia item,
        CancellationToken cancellationToken)
    {
        var content = await library.GetAsync(item, cancellationToken);
        var issued = (await edge.CallAsync(author, HttpMethod.Post, issuePath, issueBody, cancellationToken)).Body;
        var blobName = Json.Required(issued, "blobName", "The upload");
        var contentType = Json.Required(issued, "contentType", "The upload");
        if (long.TryParse(
            Json.Text(issued, "maxBytes"),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var maxBytes) && content.LongLength > maxBytes)
        {
            throw new SeedingException($"The media item {item.Id} for {course} is larger than the upload Editorial issued allows.");
        }

        var uploadUrl = Accepted(Json.Required(issued, "uploadUrl", "The upload"), course, item);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Put,
                uploadUrl)
            { Content = new ByteArrayContent(content) };
            request.Headers.Add("x-ms-blob-type", "BlockBlob");
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new SeedingException($"Uploading the media item {item.Id} for {course} was refused by the storage with {(int)response.StatusCode}.");
            }
        }
        catch (HttpRequestException failure)
        {
            throw new SeedingException($"Uploading the media item {item.Id} for {course} did not reach the storage ({failure.HttpRequestError}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SeedingException($"Uploading the media item {item.Id} for {course} timed out.");
        }

        files++;
        bytes += content.LongLength;
        uploadedItems.Add(item.Id);
        return blobName;
    }

    /// <summary>The upload URL, a credential, once it is where the target allows: checked before anything is sent to it.</summary>
    private Uri Accepted(
        string uploadUrl,
        string course,
        DemoMedia item)
    {
        if (!Uri.TryCreate(
            uploadUrl,
            UriKind.Absolute,
            out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new SeedingException($"The upload URL Editorial issued for {course} ({item.Id}) was refused: it is no http or https URL.");
        }

        if (staging && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new SeedingException($"The upload URL Editorial issued for {course} ({item.Id}) was refused: it must be https with the target Staging.");
        }

        if (!staging && !uri.IsLoopback)
        {
            throw new SeedingException($"The upload URL Editorial issued for {course} ({item.Id}) was refused: it must name a loopback host with the target Local.");
        }

        return uri;
    }
}
