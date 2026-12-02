using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: a course version's description and thumbnail through the edge, as the editor's form sets them: the description
/// with a PUT, the thumbnail by asking for an upload URL, a PUT of the image straight to the storage emulator, and a PUT
/// of the name it was uploaded under. Every step asserts that the edge accepted it, naming the request when it did not.
/// </summary>
internal static class EditorialThumbnails
{
    /// <summary>A real 1×1 PNG.</summary>
    public static readonly byte[] SmallPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    /// <summary>Talks to the storage emulator directly, as the editor's browser does with a signed URL.</summary>
    public static readonly HttpClient Storage = new();

    public static Uri VersionPath(
        Guid id,
        string rest = "") =>
        new($"/editorial/course-versions/{id}{(rest.Length == 0 ? string.Empty : "/" + rest)}", UriKind.Relative);

    public static async Task DescribeAsync(
        HttpClient client,
        Guid id,
        string description,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var described = await client.PutAsJsonAsync(
            VersionPath(id, "description"),
            new { description },
            cancellationToken);
        await ShouldAnswerAsync(described, HttpStatusCode.NoContent, cancellationToken);
    }

    public static async Task<ThumbnailUpload> RequestUploadAsync(
        HttpClient client,
        Guid id,
        string type,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var requested = await client.PostAsJsonAsync(
            VersionPath(id, "thumbnail-uploads"),
            new { type },
            cancellationToken);
        await ShouldAnswerAsync(requested, HttpStatusCode.OK, cancellationToken);
        return (await requested.Content.ReadFromJsonAsync<ThumbnailUpload>(cancellationToken)).ShouldNotBeNull();
    }

    /// <summary>Uploads as the browser does: a PUT of a block blob with the content type the upload names, unless told another.</summary>
    public static async Task PutBlobAsync(
        ThumbnailUpload upload,
        byte[] content,
        CancellationToken cancellationToken,
        string? contentType = null)
    {
        Ensure.That(upload).IsNotNull();

        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            upload.UploadUrl)
        { Content = new ByteArrayContent(content) };
        request.Headers.Add("x-ms-blob-type", "BlockBlob");
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType ?? upload.ContentType);
        using var put = await Storage.SendAsync(request, cancellationToken);
        put.StatusCode.ShouldBe(HttpStatusCode.Created, await put.Content.ReadAsStringAsync(cancellationToken));
    }

    public static Task<HttpResponseMessage> SetThumbnailAsync(
        HttpClient client,
        Guid id,
        string? file,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        return client.PutAsJsonAsync(VersionPath(id, "thumbnail"), new { file }, cancellationToken);
    }

    /// <summary>Requests a PNG upload, uploads <see cref="SmallPng"/> under it and makes it the version's thumbnail: the name it was uploaded under.</summary>
    public static async Task<string> UploadPngThumbnailAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);
        await PutBlobAsync(upload, SmallPng, cancellationToken);
        using var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken);
        await ShouldAnswerAsync(set, HttpStatusCode.NoContent, cancellationToken);
        return upload.BlobName;
    }

    /// <summary>
    /// A new course whose first version has a description and a PNG thumbnail, submitted and approved by
    /// <paramref name="editor"/> and published by <paramref name="publisher"/>, another editor, as four eyes requires.
    /// </summary>
    public static async Task<EditorialWorkflow.WorkflowDraft> PublishedWithDetailsAsync(
        HttpClient editor,
        HttpClient publisher,
        string description,
        CancellationToken cancellationToken)
    {
        var draft = await EditorialWorkflow.ReadyToSubmitAsync(editor, cancellationToken);
        await DescribeAsync(editor, draft.Id, description, cancellationToken);
        await UploadPngThumbnailAsync(editor, draft.Id, cancellationToken);
        await EditorialWorkflow.SubmitAsync(editor, draft.Id, cancellationToken);
        await EditorialWorkflow.ApproveAllAsync(editor, draft.Id, cancellationToken);
        await EditorialWorkflow.PublishAsync(publisher, draft.Id, cancellationToken);
        return draft;
    }

    public static async Task ShouldAnswerAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        CancellationToken cancellationToken)
    {
        Ensure.That(response).IsNotNull();

        response.StatusCode.ShouldBe(
            status,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
    }

    public sealed record ThumbnailUpload(
        string BlobName,
        Uri UploadUrl,
        DateTimeOffset ExpiresAt,
        string ContentType,
        long MaxBytes);
}
