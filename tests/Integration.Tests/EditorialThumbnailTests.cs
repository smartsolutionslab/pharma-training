using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: an editor uploads a draft's thumbnail straight to the module's container through a URL the edge hands out,
/// then sets it with the name it was given: the module checks that the name was issued for the version's thumbnails and
/// that the blob is a PNG, JPEG or WebP image of at most 2 MiB before it records it. The version then answers a read URL
/// on it, signed as an attachment of its type, which the storage service serves with the same bytes.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialThumbnailTests(AspireFixture aspire)
{
    private const long TwoMiB = 2_097_152;

    private static readonly byte[] SmallPdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");

    [Fact]
    public async Task An_editor_uploads_a_png_sets_it_as_the_thumbnail_and_reads_it_back_as_an_attachment_with_the_same_bytes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        var now = TimeProvider.System.GetUtcNow();

        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);
        upload.BlobName.ShouldStartWith($"course-versions/{id:D}/thumbnails/");
        upload.BlobName.ShouldEndWith(".png");
        upload.ContentType.ShouldBe("image/png");
        upload.MaxBytes.ShouldBe(TwoMiB);
        upload.ExpiresAt.ShouldBeInRange(now.AddMinutes(14), now.AddMinutes(16));
        await PutBlobAsync(upload, SmallPng, cancellationToken);

        using (var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken))
        {
            await ShouldAnswerAsync(set, HttpStatusCode.NoContent, cancellationToken);
        }

        var thumbnailUrl = (await ReadAsync(client, id, cancellationToken)).ThumbnailUrl.ShouldNotBeNull();
        var query = HttpUtility.ParseQueryString(thumbnailUrl.Query);
        query["sp"].ShouldBe("r");
        query["rsct"].ShouldBe("image/png");
        query["rscd"].ShouldBe("attachment");
        using var fetched = await Storage.GetAsync(thumbnailUrl, cancellationToken);
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK);
        fetched.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/png");
        fetched.Content.Headers.ContentDisposition.ShouldNotBeNull().DispositionType.ShouldBe("attachment");
        (await fetched.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(SmallPng);
    }

    [Theory]
    [InlineData("Jpeg", ".jpg", "image/jpeg")]
    [InlineData("Webp", ".webp", "image/webp")]
    public async Task An_upload_url_for_a_jpeg_or_webp_names_its_extension_and_content_type(
        string type,
        string extension,
        string contentType)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);

        var upload = await RequestUploadAsync(client, id, type, cancellationToken);

        upload.BlobName.ShouldStartWith($"course-versions/{id:D}/thumbnails/");
        upload.BlobName.ShouldEndWith(extension);
        upload.ContentType.ShouldBe(contentType);
    }

    [Fact]
    public async Task A_pdf_uploaded_as_a_png_is_not_accepted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);
        await PutBlobAsync(upload, SmallPdf, cancellationToken, contentType: "image/png");

        using var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken);

        await ShouldBeRefusedAsync(
            set,
            HttpStatusCode.BadRequest,
            "editorial.thumbnail-not-accepted",
            cancellationToken);
        (await ReadAsync(client, id, cancellationToken)).ThumbnailUrl.ShouldBeNull();
    }

    [Fact]
    public async Task A_png_of_2_mib_and_one_byte_is_not_accepted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);
        var tooLarge = new byte[TwoMiB + 1];
        SmallPng.CopyTo(tooLarge, 0);
        await PutBlobAsync(upload, tooLarge, cancellationToken);

        using var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken);

        await ShouldBeRefusedAsync(
            set,
            HttpStatusCode.BadRequest,
            "editorial.thumbnail-not-accepted",
            cancellationToken);
    }

    [Fact]
    public async Task A_name_issued_but_never_uploaded_is_a_conflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);

        using var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken);

        await ShouldBeRefusedAsync(set, HttpStatusCode.Conflict, "editorial.upload-not-found", cancellationToken);
    }

    [Fact]
    public async Task A_chapters_pdf_is_no_thumbnail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        using var requested = await client.PostAsJsonAsync(
            VersionPath(id, "uploads"),
            new { kind = "Pdf" },
            cancellationToken);
        await ShouldAnswerAsync(requested, HttpStatusCode.OK, cancellationToken);
        var chapterUpload = (await requested.Content.ReadFromJsonAsync<ThumbnailUpload>(cancellationToken)).ShouldNotBeNull();
        await PutBlobAsync(chapterUpload, SmallPdf, cancellationToken);

        using var set = await SetThumbnailAsync(client, id, chapterUpload.BlobName, cancellationToken);

        await ShouldBeRefusedAsync(
            set,
            HttpStatusCode.BadRequest,
            "editorial.invalid-thumbnail-file",
            cancellationToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://probeaccount.blob.core.windows.net/editorial/course-versions/x.png?sig=fake")]
    public async Task A_file_that_is_missing_blank_or_a_url_is_an_invalid_thumbnail_file(string? file)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);

        using var set = await SetThumbnailAsync(client, id, file, cancellationToken);

        await ShouldBeRefusedAsync(
            set,
            HttpStatusCode.BadRequest,
            "editorial.invalid-thumbnail-file",
            cancellationToken);
    }

    [Theory]
    [InlineData("""{"type":"Gif"}""")]
    [InlineData("""{"type":0}""")]
    [InlineData("""{"type":"Svg"}""")]
    [InlineData("{}")]
    [InlineData("")]
    public async Task A_type_that_is_not_png_jpeg_or_webp_gets_no_upload_url(string body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var requested = await client.PostAsync(VersionPath(id, "thumbnail-uploads"), content, cancellationToken);

        await ShouldBeRefusedAsync(
            requested,
            HttpStatusCode.BadRequest,
            "editorial.invalid-thumbnail-type",
            cancellationToken);
    }

    [Fact]
    public async Task A_removed_thumbnail_is_gone_and_removing_it_again_succeeds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        await UploadPngThumbnailAsync(client, id, cancellationToken);
        (await ReadAsync(client, id, cancellationToken)).ThumbnailUrl.ShouldNotBeNull();

        using (var removed = await client.DeleteAsync(VersionPath(id, "thumbnail"), cancellationToken))
        {
            await ShouldAnswerAsync(removed, HttpStatusCode.NoContent, cancellationToken);
        }

        (await ReadAsync(client, id, cancellationToken)).ThumbnailUrl.ShouldBeNull();
        using var again = await client.DeleteAsync(VersionPath(id, "thumbnail"), cancellationToken);
        await ShouldAnswerAsync(again, HttpStatusCode.NoContent, cancellationToken);
    }

    [Fact]
    public async Task An_unknown_version_and_the_empty_guid_are_not_found_on_every_route()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");

        foreach (var id in new[] { Guid.CreateVersion7(), Guid.Empty })
        {
            using (var requested = await client.PostAsJsonAsync(
                VersionPath(id, "thumbnail-uploads"),
                new { type = "Png" },
                cancellationToken))
            {
                await ShouldBeRefusedAsync(
                    requested,
                    HttpStatusCode.NotFound,
                    "editorial.course-version-not-found",
                    cancellationToken);
            }

            using (var set = await SetThumbnailAsync(
                client,
                id,
                $"course-versions/{id:D}/thumbnails/{Guid.CreateVersion7():D}.png",
                cancellationToken))
            {
                await ShouldBeRefusedAsync(
                    set,
                    HttpStatusCode.NotFound,
                    "editorial.course-version-not-found",
                    cancellationToken);
            }

            using var removed = await client.DeleteAsync(VersionPath(id, "thumbnail"), cancellationToken);
            await ShouldBeRefusedAsync(
                removed,
                HttpStatusCode.NotFound,
                "editorial.course-version-not-found",
                cancellationToken);
        }
    }

    /// <summary>A version in review takes no content: none of the three routes changes it.</summary>
    [Fact]
    public async Task Every_thumbnail_route_is_refused_on_a_version_in_review()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var draft = await EditorialWorkflow.ReadyToSubmitAsync(client, cancellationToken);
        await DescribeAsync(client, draft.Id, "Hygiene in der Apotheke.", cancellationToken);
        var upload = await RequestUploadAsync(client, draft.Id, "Png", cancellationToken);
        await PutBlobAsync(upload, SmallPng, cancellationToken);
        await EditorialWorkflow.SubmitAsync(client, draft.Id, cancellationToken);

        using (var requested = await client.PostAsJsonAsync(
            VersionPath(draft.Id, "thumbnail-uploads"),
            new { type = "Png" },
            cancellationToken))
        {
            await ShouldBeRefusedAsync(requested, HttpStatusCode.Conflict, "editorial.not-a-draft", cancellationToken);
        }

        using (var set = await SetThumbnailAsync(client, draft.Id, upload.BlobName, cancellationToken))
        {
            await ShouldBeRefusedAsync(set, HttpStatusCode.Conflict, "editorial.not-a-draft", cancellationToken);
        }

        using var removed = await client.DeleteAsync(VersionPath(draft.Id, "thumbnail"), cancellationToken);
        await ShouldBeRefusedAsync(removed, HttpStatusCode.Conflict, "editorial.not-a-draft", cancellationToken);
        (await ReadAsync(client, draft.Id, cancellationToken)).ThumbnailUrl.ShouldBeNull();
    }

    private static async Task<Guid> CreateAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(
            new Uri("/editorial/courses", UriKind.Relative),
            new { title = $"Hygiene {Guid.CreateVersion7()}" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<VersionView> ReadAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(VersionPath(id), cancellationToken);
        await ShouldAnswerAsync(response, HttpStatusCode.OK, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body);
        document.RootElement.TryGetProperty(
            "thumbnailUrl",
            out var thumbnailUrl).ShouldBeTrue($"GET {VersionPath(id)} answers no thumbnailUrl: {body}");
        return new VersionView(thumbnailUrl.ValueKind == JsonValueKind.Null ? null : new Uri(thumbnailUrl.GetString().ShouldNotBeNull()));
    }

    private static async Task ShouldBeRefusedAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        CancellationToken cancellationToken)
    {
        await ShouldAnswerAsync(response, status, cancellationToken);
        (await EditorialWorkflow.CodeOfAsync(response, cancellationToken)).ShouldBe(code);
    }

    private sealed record VersionView(Uri? ThumbnailUrl);
}
