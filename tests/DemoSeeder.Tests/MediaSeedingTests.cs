using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// Video chapters and thumbnails on drafts (#505, docs/adr/0056): each media item the manifest pins is downloaded once per
/// run from its stock CDN, without a credential, and checked against its length and sha256; then uploaded through
/// Editorial's endpoints as an editor's browser does (docs/adr/0002, 0051): ask for an upload, PUT the bytes to its URL
/// (a SAS: loopback with the target Local, https with Staging, never printed), then add the chapter or set the
/// thumbnail. A version that is no draft gets nothing, a draft only what it misses, and a seeded application neither
/// downloads nor uploads. Downloads and uploads are reported in one line before the created line.
/// </summary>
public class MediaSeedingTests
{
    private const string Uploads = "/editorial/course-versions/{id}/uploads";

    private const string ThumbnailUploads = "/editorial/course-versions/{id}/thumbnail-uploads";

    private const string Thumbnail = "/editorial/course-versions/{id}/thumbnail";

    private const string Chapters = "/editorial/course-versions/{id}/chapters";

    private const string Submit = "/editorial/course-versions/{id}/submit";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task A_video_chapter_is_uploaded_then_added_with_the_blob_name_and_the_manifests_duration()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia());

        var chapters = harness.App.Api.ChaptersOf(Plans.VideoCourse, 1);
        chapters.Select(chapter => (chapter.Title, chapter.Kind)).ShouldBe([("Kapitel 1", "Text"), (Plans.VideoChapter, "Video"), ("Kapitel 3", "Text")]);
        var video = chapters.Single(chapter => chapter.Kind == "Video");
        video.DurationSeconds.ShouldBe(20, "The chapter's duration is the manifest's durationSeconds.");
        video.File.ShouldNotBeNull();
        harness.App.Storage.Blobs.ShouldContainKey(video.File);
        harness.App.Storage.Blobs[video.File].ContentType.ShouldBe("video/mp4");
        harness.App.Storage.Blobs[video.File].Content.ShouldBe(
            Plans.VideoBytes,
            "The blob holds the downloaded bytes.");

        var requests = harness.App.Requests;
        var issued = Index(
            requests,
            request => request.Origin == "edge" && request.Method == "POST" && request.Route == Uploads);
        var put = Index(
            requests,
            request => request.Origin == "blob" && request.Method == "PUT" && request.Path.EndsWith(
                video.File,
                StringComparison.Ordinal));
        var added = Index(
            requests,
            request => request.Origin == "edge" && request.Method == "POST" && request.Route == Chapters && Text(
                request,
                "kind") == "Video");
        issued.ShouldBeGreaterThanOrEqualTo(0, "The seeder asked Editorial for no video upload.");
        put.ShouldBeGreaterThan(issued, "The bytes are PUT to the upload URL Editorial issued.");
        added.ShouldBeGreaterThan(put, "The chapter is added once its bytes are uploaded.");

        requests[issued].User.ShouldBe(Plans.Author);
        Text(requests[issued], "kind").ShouldBe("Video");
        requests[put].Headers.ShouldContainKeyAndValue("x-ms-blob-type", "BlockBlob");
        requests[put].Headers.ShouldContainKeyAndValue("Content-Type", "video/mp4");
        requests[put].Content.ToArray().ShouldBe(Plans.VideoBytes.ToArray());
        requests[added].User.ShouldBe(Plans.Author);
        Text(requests[added], "title").ShouldBe(Plans.VideoChapter);
        Text(requests[added], "file").ShouldBe(video.File, "The chapter names the blob Editorial issued.");
        Body(requests[added])["durationSeconds"].ShouldNotBeNull().GetValue<int>().ShouldBe(20);
        harness.App.BlobRequests.Count(request => request.Method == "PUT").ShouldBe(2, "One video and one thumbnail.");
    }

    [Fact]
    public async Task A_thumbnail_is_uploaded_then_set_before_the_version_is_submitted()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia());

        var thumbnail = harness.App.Api.ThumbnailOf(
            Plans.VideoCourse,
            1).ShouldNotBeNull("The version has no thumbnail.");
        harness.App.Storage.Blobs.ShouldContainKey(thumbnail);
        harness.App.Storage.Blobs[thumbnail].ContentType.ShouldBe("image/jpeg");
        harness.App.Storage.Blobs[thumbnail].Content.ShouldBe(Plans.ImageBytes);

        var requests = harness.App.Requests;
        var issued = Index(
            requests,
            request => request.Origin == "edge" && request.Method == "POST" && request.Route == ThumbnailUploads);
        var put = Index(
            requests,
            request => request.Origin == "blob" && request.Method == "PUT" && request.Path.EndsWith(
                thumbnail,
                StringComparison.Ordinal));
        var set = Index(
            requests,
            request => request.Origin == "edge" && request.Method == "PUT" && request.Route == Thumbnail);
        var submitted = Index(
            requests,
            request => request.Origin == "edge" && request.Method == "POST" && request.Route == Submit);
        issued.ShouldBeGreaterThanOrEqualTo(0, "The seeder asked Editorial for no thumbnail upload.");
        put.ShouldBeGreaterThan(issued);
        set.ShouldBeGreaterThan(put, "The thumbnail is set once its bytes are uploaded.");
        submitted.ShouldBeGreaterThan(
            set,
            "The thumbnail is set while the version is a draft, before it is submitted.");

        Text(requests[issued], "type").ShouldBe("Jpeg", "The type follows the item's contentType, image/jpeg.");
        requests[put].Headers.ShouldContainKeyAndValue("x-ms-blob-type", "BlockBlob");
        requests[put].Headers.ShouldContainKeyAndValue("Content-Type", "image/jpeg");
        requests[put].Content.ToArray().ShouldBe(Plans.ImageBytes.ToArray());
        requests[set].User.ShouldBe(Plans.Author);
        Text(requests[set], "file").ShouldBe(thumbnail);
    }

    [Fact]
    public async Task The_put_to_storage_carries_no_authorization_header_and_no_content_disposition_or_encoding()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia());

        var puts = harness.App.BlobRequests;
        puts.ShouldNotBeEmpty();
        foreach (var put in puts)
        {
            put.Method.ShouldBe("PUT");
            put.Headers.Keys.Where(header => !header.Equals("x-ms-blob-type", StringComparison.OrdinalIgnoreCase)
                    && !header.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)
                    && !header.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                .ShouldBeEmpty($"A PUT to storage carries x-ms-blob-type and Content-Type and nothing else (no Authorization, Cookie, Content-Disposition or Content-Encoding): {put}");
        }
    }

    [Fact]
    public async Task A_download_carries_no_authorization_header()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia());

        var downloads = harness.App.MediaRequests;
        downloads.Select(request => request.Address?.AbsoluteUri).ShouldBe(
            [Plans.VideoDownload, Plans.ImageDownload],
            ignoreOrder: true);
        foreach (var download in downloads)
        {
            download.Method.ShouldBe("GET");
            download.Headers.Keys.ShouldNotContain("Authorization", $"A download carries no credential: {download}");
            download.Headers.Keys.ShouldNotContain("Cookie", $"A download carries no credential: {download}");
        }
    }

    [Fact]
    public async Task Each_media_item_is_downloaded_once_per_run_however_many_courses_use_it()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia(courses: 3, thumbnail: true));

        harness.App.MediaRequests.Select(request => request.Address?.AbsoluteUri).ShouldBe(
            [Plans.VideoDownload, Plans.ImageDownload],
            ignoreOrder: true,
            "Three courses use the video and the image; each is downloaded once.");
        harness.App.BlobRequests.Count(request => request.Method == "PUT").ShouldBe(
            6,
            "Each course's version holds its own blobs: three videos and three thumbnails.");
        harness.App.Api.Versions.ShouldAllBe(version => version.Status == "Published");
    }

    [Theory]
    [InlineData("video")]
    [InlineData("image")]
    public async Task A_download_whose_hash_differs_from_the_manifest_stops_the_run_naming_the_item(string which)
    {
        var harness = Harness();
        var (item, download, bytes, contentType) = Item(which);
        List<byte> changed = [.. bytes];
        changed[^1] ^= 0xFF;
        harness.App.Media.Serve(new Uri(download), changed, contentType);

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A download that differs from its sha256 should stop the run. Output:\n{output}");
        output.ShouldContain(item.Id, Case.Sensitive, "The failure names the media item.");
        NamesNoUrl(output, download);
        harness.App.Storage.Blobs.Values.ShouldNotContain(
            blob => blob.Content.SequenceEqual(changed),
            "Bytes that were not licence-checked are never uploaded.");
    }

    [Fact]
    public async Task A_download_whose_length_differs_stops_the_run()
    {
        var harness = Harness();
        harness.App.Media.Serve(
            new Uri(Plans.VideoDownload),
            [.. Plans.VideoBytes, .. "more"u8.ToArray()],
            "video/mp4");

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A download longer than its bytes should stop the run. Output:\n{output}");
        output.ShouldContain(Plans.Video.Id, Case.Sensitive);
        NamesNoUrl(output, Plans.VideoDownload);
        harness.App.Api.ChaptersOf(Plans.VideoCourse, 1).ShouldNotContain(chapter => chapter.Kind == "Video");
    }

    /// <summary>
    /// Review of #574: a server that sends its headers and then stalls must not hold the run forever. The download, body
    /// included, has a deadline on the seeder's clock; past it the run stops naming the item.
    /// </summary>
    [Fact]
    public async Task A_download_whose_body_stalls_stops_the_run_naming_the_item_once_its_deadline_passes()
    {
        var harness = Harness();
        harness.App.Media.Stall(new Uri(Plans.VideoDownload), "video/mp4");

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A stalled download should stop the run. Output:\n{output}");
        output.ShouldContain(Plans.Video.Id, Case.Sensitive);
        output.ShouldContain("timed out", Case.Sensitive);
        NamesNoUrl(output, Plans.VideoDownload);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_download_answered_other_than_200_stops_the_run_naming_the_item_and_status(HttpStatusCode status)
    {
        var harness = Harness();
        harness.App.Media.Answer(new Uri(Plans.ImageDownload), status);

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A download answered {(int)status} should stop the run. Output:\n{output}");
        output.ShouldContain(Plans.Image.Id, Case.Sensitive);
        output.ShouldContain(
            ((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Case.Sensitive,
            "The failure names the status.");
        NamesNoUrl(output, Plans.ImageDownload);
        harness.App.MediaRequests.Count(request => request.Address?.AbsoluteUri == Plans.ImageDownload).ShouldBe(
            1,
            "A download is not retried, and a redirect is not followed.");
    }

    [Theory]
    [InlineData("https://storage.example.com")]
    [InlineData("http://10.0.0.5:10000")]
    public async Task An_upload_url_that_is_not_loopback_with_the_target_Local_is_refused_before_the_put(string storage)
    {
        var harness = Harness();
        harness.App.Storage.Origin = new Uri(storage);

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        UploadRefused(harness, exitCode, new Uri(storage).Host);
    }

    [Fact]
    public async Task An_upload_url_that_is_not_https_with_the_target_Staging_is_refused_before_the_put()
    {
        var harness = StagingSettings.Harness();
        harness.App.Mail.RequiredAuth = StagingSettings.MailpitAuth;
        Plans.ServeMedia(harness.App);
        harness.App.Storage.Origin = new Uri("http://storage.staging.example.com");

        var exitCode = await harness.RunAsync(Plans.WithMedia(), StagingSettings.Build());

        UploadRefused(harness, exitCode, "storage.staging.example.com");
    }

    [Fact]
    public async Task An_https_upload_url_is_accepted_with_the_target_Staging()
    {
        var harness = StagingSettings.Harness();
        harness.App.Mail.RequiredAuth = StagingSettings.MailpitAuth;
        Plans.ServeMedia(harness.App);
        harness.App.Storage.Origin = new Uri("https://storage.staging.example.com");

        var exitCode = await harness.RunAsync(Plans.WithMedia(), StagingSettings.Build());

        exitCode.ShouldBe(
            0,
            $"Staging's storage is https. Output:\n{harness.Output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.BlobRequests.Count(request => request.Method == "PUT" && request.Status == 201).ShouldBe(2);
        harness.Output.ToString().ShouldNotContain(FakeStorage.Signature, Case.Sensitive);
    }

    [Fact]
    public async Task A_put_refused_by_storage_stops_the_run_naming_the_course_and_item_never_the_url()
    {
        var harness = Harness();
        harness.App.Storage.RefuseNextPut = HttpStatusCode.Forbidden;

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A refused PUT should stop the run. Output:\n{output}");
        output.ShouldContain(Plans.VideoCourse, Case.Sensitive, "The failure names the course.");
        (output.Contains(
            Plans.Video.Id,
            StringComparison.Ordinal) || output.Contains(
                Plans.Image.Id,
                StringComparison.Ordinal)).ShouldBeTrue($"The failure names the media item. Output:\n{output}");
        output.ShouldContain("403", Case.Sensitive, "The failure names the status.");
        output.ShouldNotContain(FakeStorage.Signature, Case.Sensitive, "The upload URL is a credential.");
        output.ShouldNotContain("sig=", Case.Sensitive);
        output.ShouldNotContain(
            harness.App.Storage.Origin.Authority,
            Case.Sensitive,
            "The failure names the step, never the upload URL.");
        harness.App.BlobRequests.Count.ShouldBe(1, "A PUT is sent once and never retried.");
    }

    [Fact]
    public async Task A_second_run_downloads_nothing_uploads_nothing_and_creates_nothing()
    {
        var harness = Harness();
        await harness.SeedAsync(Plans.WithMedia());
        harness.App.BlobRequests.ShouldNotBeEmpty("The first run uploads the video and the thumbnail.");
        harness.App.Forget();
        harness.Output.GetStringBuilder().Clear();

        var exitCode = await harness.RunAsync(Plans.WithMedia());

        exitCode.ShouldBe(0, $"The second run failed. Output:\n{harness.Output}");
        harness.App.EdgeRequests.Where(request => request.IsWrite).Select(request => request.ToString())
            .ShouldBeEmpty("A second run issues only GETs to the edge: no upload is even asked for.");
        harness.App.MediaRequests.ShouldBeEmpty("A second run downloads nothing.");
        harness.App.BlobRequests.ShouldBeEmpty("A second run uploads nothing.");
        harness.Output.ToString().ShouldContain("Demo data: 0 created");
        harness.Output.ToString().ShouldNotContain("Demo data: uploaded", Case.Sensitive);
    }

    [Fact]
    public async Task A_draft_missing_only_its_video_chapter_gets_only_that()
    {
        var harness = Harness();
        var plan = Plans.WithMedia(courses: 1, thumbnail: false);
        harness.App.FailOnce(HttpMethod.Post, Chapters, after: 1);
        (await harness.RunAsync(plan)).ShouldNotBe(0, "The run should stop at the video chapter.");
        harness.App.Api.ChaptersOf(
            Plans.VideoCourse,
            1).Select(chapter => chapter.Title).ShouldBe(
                ["Kapitel 1"],
                "The first run leaves a draft without its video chapter.");
        harness.App.Forget();

        await harness.SeedAsync(plan);

        harness.App.MediaRequests.Select(request => request.Address?.AbsoluteUri).ShouldBe(
            [Plans.VideoDownload],
            "One download: the video.");
        Writes(harness, Uploads).ShouldBe(1, "One upload is asked for.");
        harness.App.BlobRequests.Count(request => request.Method == "PUT").ShouldBe(1, "One PUT.");
        var added = harness.App.EdgeRequests.Where(request => request.Method == "POST" && request.Route == Chapters).ToList();
        added.Where(request => Text(
            request,
            "kind") == "Video").Select(request => Text(
                request,
                "title")).ShouldBe([Plans.VideoChapter], "One video chapter is added.");
        added.Select(request => Text(
            request,
            "title")).ShouldNotContain("Kapitel 1", "The chapter the draft holds is not added again.");
        Writes(harness, ThumbnailUploads).ShouldBe(0, "The plan names no thumbnail.");
        harness.App.Api.ChaptersOf(
            Plans.VideoCourse,
            1).Select(chapter => chapter.Title).ShouldBe(["Kapitel 1", Plans.VideoChapter, "Kapitel 3"]);
        harness.App.Api.Versions.ShouldBe([(Plans.VideoCourse, 1, "Published")]);
    }

    [Fact]
    public async Task A_draft_whose_thumbnail_is_set_gets_no_thumbnail_upload()
    {
        var harness = Harness();
        harness.App.FailOnce(HttpMethod.Post, Submit);
        (await harness.RunAsync(Plans.WithMedia())).ShouldNotBe(0, "The run should stop at the submit.");
        var thumbnail = harness.App.Api.ThumbnailOf(
            Plans.VideoCourse,
            1).ShouldNotBeNull("The first run set the thumbnail before it submitted.");
        harness.App.Forget();

        await harness.SeedAsync(Plans.WithMedia());

        Writes(harness, ThumbnailUploads).ShouldBe(0, "A draft whose thumbnail is set gets no thumbnail upload.");
        Writes(harness, Thumbnail).ShouldBe(0, "Nor is its thumbnail set again.");
        harness.App.MediaRequests.ShouldBeEmpty("Nothing the draft misses needs a download.");
        harness.App.BlobRequests.ShouldBeEmpty();
        harness.App.Api.ThumbnailOf(Plans.VideoCourse, 1).ShouldBe(thumbnail);
        harness.App.Api.Versions.ShouldBe([(Plans.VideoCourse, 1, "Published")]);
    }

    [Fact]
    public async Task A_published_version_gets_no_download_and_no_upload()
    {
        var harness = Harness();
        await harness.SeedAsync(Plans.WithTextOnlyVideoCourse());
        harness.App.Api.Versions.ShouldBe([(Plans.VideoCourse, 1, "Published")]);
        harness.App.Forget();

        await harness.SeedAsync(Plans.WithMedia());

        harness.App.MediaRequests.ShouldBeEmpty("A published version gets nothing, so nothing is downloaded.");
        harness.App.BlobRequests.ShouldBeEmpty("A published version gets nothing, so nothing is uploaded.");
        harness.App.EdgeRequests.Where(request => request.IsWrite && request.Route.StartsWith(
            "/editorial/",
            StringComparison.Ordinal)).Select(request => request.ToString())
            .ShouldBeEmpty("A published version gets no chapter, no thumbnail and no upload.");
        harness.App.Api.ThumbnailOf(Plans.VideoCourse, 1).ShouldBeNull();
        harness.App.Api.ChaptersOf(Plans.VideoCourse, 1).ShouldAllBe(chapter => chapter.Kind == "Text");
    }

    [Fact]
    public async Task The_run_reports_the_files_and_megabytes_it_uploaded_before_the_created_line()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia(courses: 2, thumbnail: true));

        var lines = harness.Output.ToString().Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var uploaded = Array.FindIndex(
            lines,
            line => Regex.IsMatch(
                line,
                @"^Demo data: uploaded 4 files \(\d+(\.\d+)? MB\) from 2 media items\.$",
                RegexOptions.None,
                MatchTimeout));
        uploaded.ShouldBeGreaterThanOrEqualTo(
            0,
            $"Two courses' videos and thumbnails are 4 files from 2 media items. Output:\n{harness.Output}");
        Regex.IsMatch(
            lines[^1],
            @"^Demo data: [1-9]\d* created$",
            RegexOptions.None,
            MatchTimeout).ShouldBeTrue($"The created line stays the last. Output:\n{harness.Output}");
        uploaded.ShouldBe(lines.Length - 2, "The upload line comes right before the created line.");

        harness.Output.GetStringBuilder().Clear();
        await harness.SeedAsync(Plans.WithMedia(courses: 2, thumbnail: true));

        harness.Output.ToString().ShouldNotContain(
            "Demo data: uploaded",
            Case.Sensitive,
            "Nothing uploaded, no upload line.");
    }

    [Fact]
    public async Task The_course_versions_are_listed_once_per_pass_not_once_per_course()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia(courses: 4, thumbnail: false));

        var lists = harness.App.EdgeRequests.Count(request => request.Method == "GET" && request.Route == "/editorial/course-versions"
            && FakeRoute.Pairs(request.Query).GetValueOrDefault("page") == "1");
        lists.ShouldBeInRange(
            1,
            2,
            "Four courses in two passes (first versions, second versions): the list is read once per pass, not once per course.");
    }

    [Fact]
    public async Task Every_media_route_the_seeder_calls_is_in_the_openapi_document()
    {
        var harness = Harness();

        await harness.SeedAsync(Plans.WithMedia(
            Plans.VideoScenario(Plans.Employees[0], DemoOutcome.Passed),
            Plans.VideoScenario(Plans.Employees[1], DemoOutcome.Started)));

        var called = harness.App.EdgeRequests.Select(request => (request.Method, request.Path)).Distinct().ToList();
        called.ShouldContain(call => call.Method == "POST" && call.Path.EndsWith("/uploads", StringComparison.Ordinal));
        called.ShouldContain(call => call.Method == "POST" && call.Path.EndsWith(
            "/thumbnail-uploads",
            StringComparison.Ordinal));
        called.ShouldContain(call => call.Method == "PUT" && call.Path.EndsWith(
            "/thumbnail",
            StringComparison.Ordinal));
        called.Where(call => !OpenApiDocument.Describes(call.Method, call.Path))
            .ShouldBeEmpty("The seeder calls a route web/app/openapi.json does not describe; it uses the edge's public API alone.");
        harness.App.Requests.ShouldNotContain(
            request => request.Status == 501,
            "Every call reaches a route of the fake; the blob storage and the media hosts are no edge routes.");
    }

    private static SeederHarness Harness()
    {
        var harness = new SeederHarness();
        Plans.ServeMedia(harness.App);
        return harness;
    }

    private static (DemoMedia Item, string Download, IReadOnlyList<byte> Bytes, string ContentType) Item(string which) => which == "video"
        ? (Plans.Video, Plans.VideoDownload, Plans.VideoBytes, "video/mp4")
        : (Plans.Image, Plans.ImageDownload, Plans.ImageBytes, "image/jpeg");

    private static void UploadRefused(
        SeederHarness harness,
        int exitCode,
        string storageHost)
    {
        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"The upload URL should be refused, a failed step. Output:\n{output}");
        harness.App.BlobRequests.ShouldBeEmpty("Nothing is sent to an upload URL the seeder refused.");
        output.ShouldNotContain(FakeStorage.Signature, Case.Sensitive, "The upload URL is a credential.");
        output.ShouldNotContain("sig=", Case.Sensitive);
        output.ShouldNotContain(storageHost, Case.Sensitive, "The refusal names the step, never the URL.");
    }

    private static void NamesNoUrl(
        string output,
        string download)
    {
        var url = new Uri(download);
        output.ShouldNotContain(url.AbsoluteUri, Case.Sensitive, "The failure names the media id, never the URL.");
        output.ShouldNotContain(url.AbsolutePath, Case.Sensitive, "The failure names the media id, never the URL.");
        if (url.Query.Length > 1)
        {
            output.ShouldNotContain(
                url.Query.TrimStart('?'),
                Case.Sensitive,
                "The failure never names the URL's query.");
        }
    }

    private static int Writes(
        SeederHarness harness,
        string route) => harness.App.EdgeRequests.Count(request => request.IsWrite && request.Route == route);

    private static JsonNode Body(RecordedRequest request) => JsonNode.Parse(request.Body) ?? new JsonObject();

    private static string? Text(
        RecordedRequest request,
        string field) => Body(request)[field]?.GetValue<string>();

    private static int Index(
        IReadOnlyList<RecordedRequest> requests,
        Func<RecordedRequest, bool> which) =>
        requests.Select((request, index) => (request, index)).Where(each => which(each.request)).Select(each => each.index).DefaultIfEmpty(-1).First();
}
