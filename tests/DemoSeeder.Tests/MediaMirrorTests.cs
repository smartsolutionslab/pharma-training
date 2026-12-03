namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// <c>DemoSeeder:MediaMirror</c> (#505, docs/adr/0056), a setting for tests alone: with it every media item is fetched from
/// <c>{MediaMirror}/{id}</c> instead of its download URL, and its length and hash are not checked, since a mirror serves a
/// test's synthetic bytes. It is accepted only with the target Local and a loopback http(s) URL; otherwise the settings
/// are refused with exit code 2 before any call, naming the key and never its value.
/// </summary>
public class MediaMirrorTests
{
    private const string Key = "DemoSeeder:MediaMirror";

    private const string Mirror = "http://127.0.0.1:9900";

    [Theory]
    [InlineData("http://127.0.0.1:9900")]
    [InlineData("http://localhost:9900")]
    [InlineData("https://localhost:9443")]
    public async Task A_loopback_media_mirror_is_accepted_with_the_target_Local(string mirror)
    {
        var harness = Mirrored(mirror);

        var exitCode = await harness.RunAsync(Plans.WithMedia(), LocalSettings.Build(values => values[Key] = mirror));

        exitCode.ShouldBe(
            0,
            $"A loopback mirror is accepted locally. Output:\n{harness.Output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.MediaRequests.Select(request => request.Address?.AbsoluteUri).ShouldBe(
            [$"{mirror}/{Plans.Video.Id}", $"{mirror}/{Plans.Image.Id}"],
            ignoreOrder: true,
            "The media come from the mirror.");
        harness.App.Api.ChaptersOf(Plans.VideoCourse, 1).ShouldContain(chapter => chapter.Kind == "Video");
        harness.App.Api.Versions.ShouldBe([(Plans.VideoCourse, 1, "Published")]);
    }

    [Theory]
    [InlineData("http://10.0.0.5:9900")]
    [InlineData("https://mirror.example.com")]
    public async Task A_media_mirror_that_is_not_loopback_is_refused_with_exit_2_naming_the_key_not_the_value(string mirror)
    {
        var harness = Mirrored(mirror);

        var exitCode = await harness.RunAsync(Plans.WithMedia(), LocalSettings.Build(values => values[Key] = mirror));

        Refused(harness, exitCode, new Uri(mirror).Host);
    }

    [Theory]
    [InlineData("http://127.0.0.1:9900")]
    [InlineData("https://localhost:9443")]
    public async Task A_media_mirror_is_refused_with_the_target_Staging_even_on_loopback(string mirror)
    {
        var harness = StagingSettings.Harness();
        harness.App.Mail.RequiredAuth = StagingSettings.MailpitAuth;
        Serve(harness, mirror);

        var exitCode = await harness.RunAsync(Plans.WithMedia(), StagingSettings.Build(values => values[Key] = mirror));

        Refused(harness, exitCode, null);
    }

    [Theory]
    [InlineData("ftp://127.0.0.1/media")]
    [InlineData("file:///tmp/media")]
    [InlineData("/media")]
    [InlineData("media")]
    public async Task A_media_mirror_that_is_not_an_absolute_http_url_is_refused(string mirror)
    {
        var harness = new SeederHarness();

        var exitCode = await harness.RunAsync(Plans.WithMedia(), LocalSettings.Build(values => values[Key] = mirror));

        Refused(harness, exitCode, null);
    }

    [Fact]
    public async Task With_a_mirror_every_item_is_fetched_from_the_mirror_by_id_and_never_from_its_download_url()
    {
        var harness = Mirrored(Mirror);

        var exitCode = await harness.RunAsync(
            Plans.WithMedia(courses: 2, thumbnail: true),
            LocalSettings.Build(values => values[Key] = Mirror));

        exitCode.ShouldBe(
            0,
            $"The run failed. Output:\n{harness.Output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.MediaRequests.Select(request => request.Address?.AbsoluteUri)
            .ShouldBe(
                [$"{Mirror}/{Plans.Video.Id}", $"{Mirror}/{Plans.Image.Id}"],
                ignoreOrder: true,
                "Each item is fetched from the mirror by its id, once.");
        harness.App.Requests.ShouldNotContain(
            request => request.Address != null && (request.Address.Host.EndsWith(
                "pexels.com",
                StringComparison.Ordinal) || request.Address.Host.EndsWith("pixabay.com", StringComparison.Ordinal)),
            "With a mirror nothing is fetched from a stock CDN.");
        harness.App.Storage.Blobs.Values.Count(blob => blob.ContentType == "video/mp4").ShouldBe(2);
    }

    [Fact]
    public async Task With_a_mirror_a_length_or_hash_that_differs_from_the_manifest_is_accepted()
    {
        IReadOnlyList<byte> video = [.. Plans.VideoBytes, .. new byte[100]];
        IReadOnlyList<byte> image = [.. Plans.ImageBytes.Take(150)];
        var harness = new SeederHarness();
        harness.App.Media.Serve(new Uri($"{Mirror}/{Plans.Video.Id}"), video, "video/mp4");
        harness.App.Media.Serve(new Uri($"{Mirror}/{Plans.Image.Id}"), image, "image/jpeg");

        var exitCode = await harness.RunAsync(Plans.WithMedia(), LocalSettings.Build(values => values[Key] = Mirror));

        exitCode.ShouldBe(
            0,
            $"A mirror's synthetic bytes are not checked against the manifest. Output:\n{harness.Output}");
        var file = harness.App.Api.ChaptersOf(
            Plans.VideoCourse,
            1).Single(chapter => chapter.Kind == "Video").File.ShouldNotBeNull();
        harness.App.Storage.Blobs[file].Content.ShouldBe(video, "The mirror's bytes are uploaded as they are.");
        var thumbnail = harness.App.Api.ThumbnailOf(Plans.VideoCourse, 1).ShouldNotBeNull();
        harness.App.Storage.Blobs[thumbnail].Content.ShouldBe(image);
    }

    /// <summary>
    /// Review of #574: a download is read only up to the most bytes it may have, so an unexpectedly large answer never fills
    /// the seeder's memory. A mirror's bytes are not checked against the manifest, but they are still bounded by the
    /// kind's limit (2 MiB for an image), and more stops the run naming the item.
    /// </summary>
    [Fact]
    public async Task With_a_mirror_a_download_above_the_kinds_limit_stops_the_run_naming_the_item()
    {
        var harness = new SeederHarness();
        harness.App.Media.Serve(new Uri($"{Mirror}/{Plans.Video.Id}"), Plans.VideoBytes, "video/mp4");
        harness.App.Media.Serve(
            new Uri($"{Mirror}/{Plans.Image.Id}"),
            new byte[DemoMediaManifest.MostImageBytes + 1],
            "image/jpeg");

        var exitCode = await harness.RunAsync(Plans.WithMedia(), LocalSettings.Build(values => values[Key] = Mirror));

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"An image above 2 MiB should stop the run. Output:\n{output}");
        output.ShouldContain(Plans.Image.Id, Case.Sensitive);
        output.ShouldContain("more than 2097152 bytes", Case.Sensitive);
        harness.App.Api.ThumbnailOf(Plans.VideoCourse, 1).ShouldBeNull("Bytes above the limit are never uploaded.");
    }

    private static SeederHarness Mirrored(string mirror)
    {
        var harness = new SeederHarness();
        Serve(harness, mirror);
        return harness;
    }

    private static void Serve(
        SeederHarness harness,
        string mirror)
    {
        harness.App.Media.Serve(new Uri($"{mirror}/{Plans.Video.Id}"), Plans.VideoBytes, "video/mp4");
        harness.App.Media.Serve(new Uri($"{mirror}/{Plans.Image.Id}"), Plans.ImageBytes, "image/jpeg");
    }

    private static void Refused(
        SeederHarness harness,
        int exitCode,
        string? value)
    {
        var output = harness.Output.ToString();
        exitCode.ShouldBe(
            2,
            $"{Key} should be refused. Output:\n{output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.Requests.ShouldBeEmpty("Refused settings make no call at all.");
        output.ShouldContain(Key, Case.Sensitive, "The refusal names the key.");
        if (value is not null)
        {
            output.ShouldNotContain(value, Case.Sensitive, "The refusal names the key, never its value.");
        }
    }
}
