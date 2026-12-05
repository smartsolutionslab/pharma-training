namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// The media manifest (#505, <c>src/DemoSeeder/demo-media.json</c>): every stock video and image the seed uploads, with its
/// source page, author, licence, the day and the person who checked it, and its bytes pinned by length and sha256. Each
/// test breaks one field of an item that is valid otherwise; <see cref="DemoMediaManifest.Validate"/> answers a problem
/// that names the item's id and the field, by its name in the JSON.
/// </summary>
public class MediaManifestTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string OtherSha = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static readonly DateOnly Today = new(2026, 12, 1);

    private static readonly DemoMedia Video = new(
        Id: "pexels-video-3195394",
        Kind: DemoMediaKind.Video,
        ContentType: "video/mp4",
        Title: "Hände werden desinfiziert",
        SourcePage: "https://www.pexels.com/video/3195394/",
        Download: "https://videos.pexels.com/video-files/3195394/3195394-sd_960_540_25fps.mp4",
        Author: "Jane Doe",
        AuthorPage: "https://www.pexels.com/@jane-doe/",
        License: "Pexels License",
        LicenseUrl: "https://www.pexels.com/license/",
        CheckedOn: new DateOnly(2026, 11, 30),
        CheckedBy: "claude-local/lane-backend",
        Sha256: Sha,
        Bytes: 3_000_000,
        DurationSeconds: 12,
        Width: 1280,
        Height: 720);

    private static readonly DemoMedia Image = new(
        Id: "pixabay-image-1234567",
        Kind: DemoMediaKind.Image,
        ContentType: "image/jpeg",
        Title: "Tabletten auf einem Tisch",
        SourcePage: "https://pixabay.com/photos/pills-1234567/",
        Download: "https://cdn.pixabay.com/photo/2020/01/01/00/00/pills-1234567_640.jpg",
        Author: "John Roe",
        AuthorPage: null,
        License: "Pixabay Content License",
        LicenseUrl: "https://pixabay.com/service/license-summary/",
        CheckedOn: new DateOnly(2026, 11, 30),
        CheckedBy: "heiko",
        Sha256: OtherSha,
        Bytes: 120_000,
        DurationSeconds: null,
        Width: 640,
        Height: 427);

    [Fact]
    public void A_complete_item_is_valid()
    {
        var problems = new DemoMediaManifest([Video, Image]).Validate(Today);

        problems.ShouldBeEmpty("A Pexels video and a Pixabay image, each complete, are valid.");
        new DemoMediaManifest([Video with { CheckedOn = Today }]).Validate(Today).ShouldBeEmpty("An item checked today is valid.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_item_without_an_author_is_refused(string? author) =>
        RefusedFor(Video with { Author = author }, "author");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_item_without_a_source_page_is_refused(string? sourcePage) =>
        RefusedFor(Video with { SourcePage = sourcePage }, "sourcePage");

    [Theory]
    [InlineData("https://example.com/video/3195394/")]
    [InlineData("http://www.pexels.com/video/3195394/")]
    [InlineData("https://www.pexels.com.evil.test/video/3195394/")]
    [InlineData("https://videos.pexels.com/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    [InlineData("www.pexels.com/video/3195394/")]
    public void A_source_page_off_pexels_or_pixabay_is_refused(string sourcePage) =>
        RefusedFor(Video with { SourcePage = sourcePage }, "sourcePage");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_item_without_a_license_is_refused(string? license) =>
        RefusedFor(Video with { License = license }, "license");

    [Theory]
    [InlineData("CC BY 4.0")]
    [InlineData("CC0")]
    [InlineData("pexels license")]
    [InlineData("Pixabay License")]
    public void A_license_other_than_pexels_or_pixabay_is_refused(string license) =>
        RefusedFor(Video with { License = license }, "license");

    [Theory]
    [InlineData("Pexels License", "https://pixabay.com/service/license-summary/")]
    [InlineData("Pixabay Content License", "https://www.pexels.com/license/")]
    [InlineData("Pexels License", null)]
    [InlineData("Pexels License", "https://www.pexels.com/de-de/lizenz/")]
    public void A_license_url_that_does_not_match_the_license_is_refused(
        string license,
        string? licenseUrl) =>
        RefusedFor(Video with { License = license, LicenseUrl = licenseUrl }, "licenseUrl");

    [Fact]
    public void An_item_without_a_checked_on_date_is_refused() =>
        RefusedFor(Video with { CheckedOn = null }, "checkedOn");

    [Fact]
    public void A_checked_on_date_after_today_is_refused() =>
        RefusedFor(Video with { CheckedOn = Today.AddDays(1) }, "checkedOn");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_item_without_checked_by_is_refused(string? checkedBy) =>
        RefusedFor(Video with { CheckedBy = checkedBy }, "checkedBy");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://videos.pexels.com/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    [InlineData("https://example.com/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    [InlineData("https://videos.pexels.com.evil.test/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    [InlineData("https://www.pexels.com/download/video/3195394/")]
    [InlineData("https://user:secret@videos.pexels.com/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    [InlineData("https://videos.pexels.com:8443/video-files/3195394/3195394-sd_960_540_25fps.mp4")]
    public void A_download_that_is_not_https_on_an_allowed_host_is_refused(string? download) =>
        RefusedFor(Video with { Download = download }, "download");

    [Fact]
    public void A_download_on_each_allowed_host_is_valid()
    {
        var items = new[]
        {
            Video,
            Image with { Download = "https://images.pexels.com/photos/1/pexels-photo-1.jpeg?auto=compress&cs=tinysrgb&w=640" },
            Video with { Id = "pixabay-video-1", Download = "https://cdn.pixabay.com/video/2020/01/01/1-1_tiny.mp4", Sha256 = new string(
                'a',
                64) },
        };

        new DemoMediaManifest(items).Validate(Today).ShouldBeEmpty("videos.pexels.com, images.pexels.com and cdn.pixabay.com are the allowed download hosts.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("0123456789abcdeg0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void A_sha256_that_is_not_64_lower_case_hex_characters_is_refused(string? sha256) =>
        RefusedFor(Video with { Sha256 = sha256 }, "sha256");

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(-1)]
    public void A_video_without_a_duration_of_1_to_30_seconds_is_refused(int? durationSeconds) =>
        RefusedFor(Video with { DurationSeconds = durationSeconds }, "durationSeconds");

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void A_video_of_1_to_30_seconds_is_valid(int durationSeconds) =>
        new DemoMediaManifest([Video with { DurationSeconds = durationSeconds }]).Validate(Today).ShouldBeEmpty();

    [Fact]
    public void An_image_with_a_duration_is_refused() =>
        RefusedFor(Image with { DurationSeconds = 5 }, "durationSeconds");

    [Theory]
    [InlineData(DemoMediaKind.Video, 16_000_001)]
    [InlineData(DemoMediaKind.Image, 2_097_153)]
    public void A_video_above_16_MB_or_an_image_above_2_MiB_is_refused(
        DemoMediaKind kind,
        long bytes)
    {
        RefusedFor((kind == DemoMediaKind.Video ? Video : Image) with { Bytes = bytes }, "bytes");
        new DemoMediaManifest([Video with { Bytes = 16_000_000 }, Image with { Bytes = 2_097_152 }]).Validate(Today)
            .ShouldBeEmpty("16,000,000 bytes for a 1080p video (#505, the owner's decision of 2026-12-02) and 2 MiB (ThumbnailUploads.MaxBytes) for an image are the most.");
    }

    [Theory]
    [InlineData(DemoMediaKind.Video, 0)]
    [InlineData(DemoMediaKind.Image, 0)]
    [InlineData(DemoMediaKind.Image, -1)]
    public void An_empty_file_is_refused(
        DemoMediaKind kind,
        long bytes) =>
        RefusedFor((kind == DemoMediaKind.Video ? Video : Image) with { Bytes = bytes }, "bytes");

    [Theory]
    [InlineData(DemoMediaKind.Video, "image/png")]
    [InlineData(DemoMediaKind.Video, "video/quicktime")]
    [InlineData(DemoMediaKind.Video, null)]
    [InlineData(DemoMediaKind.Image, "video/mp4")]
    [InlineData(DemoMediaKind.Image, "image/gif")]
    [InlineData(DemoMediaKind.Image, "image/jpg")]
    [InlineData(DemoMediaKind.Image, "image/svg+xml")]
    public void A_content_type_that_does_not_match_the_kind_is_refused(
        DemoMediaKind kind,
        string? contentType) =>
        RefusedFor((kind == DemoMediaKind.Video ? Video : Image) with { ContentType = contentType }, "contentType");

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    public void An_image_may_be_a_jpeg_a_png_or_a_webp(string contentType) =>
        new DemoMediaManifest([Image with { ContentType = contentType }]).Validate(Today).ShouldBeEmpty();

    [Theory]
    [InlineData(1921, 1080)]
    [InlineData(1920, 1081)]
    [InlineData(1081, 1920)]
    [InlineData(1080, 1921)]
    [InlineData(2048, 1080)]
    [InlineData(3840, 2160)]
    public void A_video_larger_than_1080p_either_way_is_refused(
        int width,
        int height)
    {
        var problems = new DemoMediaManifest([Video with { Width = width, Height = height }]).Validate(Today);

        problems.ShouldContain(
            problem => problem.Item == Video.Id && (problem.Field == "width" || problem.Field == "height"),
            $"A {width} x {height} video should be refused. Problems: {string.Join("; ", problems)}");
        new DemoMediaManifest([Image with { Width = 6000, Height = 4000 }]).Validate(Today).ShouldBeEmpty("Images are not limited in size: cards crop them.");
    }

    /// <summary>
    /// #505, the owner's decision of 2026-12-02: a video may be 1080p, landscape or portrait, so its longer side is at most
    /// 1920 and its shorter side at most 1080.
    /// </summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(1366, 720)]
    [InlineData(720, 1366)]
    public void A_1080p_video_landscape_or_portrait_is_valid(
        int width,
        int height) =>
        new DemoMediaManifest([Video with { Width = width, Height = height }]).Validate(Today).ShouldBeEmpty();

    [Fact]
    public void Two_items_with_the_same_id_download_or_sha256_are_refused()
    {
        var other = Video with
        {
            Id = "pexels-video-1111111",
            Download = "https://videos.pexels.com/video-files/1111111/1111111-sd_960_540_25fps.mp4",
            Sha256 = new string(
            'b',
            64)
        };
        new DemoMediaManifest([Video, other]).Validate(Today).ShouldBeEmpty("Two different items are valid side by side.");

        Duplicated(other with { Id = Video.Id }, "id");
        Duplicated(other with { Download = Video.Download }, "download");
        Duplicated(other with { Sha256 = Video.Sha256 }, "sha256");
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("Pexels-Video-1")]
    [InlineData("pexels_video_1")]
    [InlineData("pexels video 1")]
    [InlineData("pexels-vidéo-1")]
    [InlineData("pexels/video/1")]
    [InlineData("pexels-video-1-pexels-video-1-pexels-video-1-pexels-video-1-x")]
    public void An_id_that_is_not_lower_case_letters_digits_and_dashes_is_refused(string id)
    {
        var problems = new DemoMediaManifest([Video with { Id = id }]).Validate(Today);

        problems.ShouldContain(
            problem => problem.Item == id && problem.Field == "id",
            $"The id '{id}' should be refused. Problems: {string.Join("; ", problems)}");
    }

    [Fact]
    public void The_embedded_manifest_loads()
    {
        typeof(SeedPlan).Assembly.GetManifestResourceNames().ShouldContain(
            name => name.EndsWith("demo-media.json", StringComparison.Ordinal),
            "The manifest is embedded in the seeder.");
        var manifest = DemoMediaManifest.Embedded;

        manifest.ShouldNotBeNull();
        manifest.Items.ShouldNotBeNull("demo-media.json is embedded in the seeder and read as { \"items\": [ ... ] }.");
        SeedPlan.Demo.Media.ShouldBe(manifest.Items, "The demo plan's media are the embedded manifest's items.");
    }

    private static void RefusedFor(
        DemoMedia item,
        string field)
    {
        var problems = new DemoMediaManifest([item]).Validate(Today);

        problems.ShouldContain(
            problem => problem.Item == item.Id && problem.Field == field,
            $"{item.Id} should be refused for {field}. Problems: {string.Join("; ", problems)}");
        // A licence that is not one of the two has no licence URL to match either.
        problems.ShouldAllBe(
            problem => problem.Field == field || (field == "license" && problem.Field == "licenseUrl"),
            $"Only {field} was broken. Problems: {string.Join("; ", problems)}");
        problems.ShouldAllBe(problem => !string.IsNullOrWhiteSpace(problem.Reason), "Each problem says what is wrong.");
    }

    private static void Duplicated(
        DemoMedia second,
        string field)
    {
        var problems = new DemoMediaManifest([Video, second]).Validate(Today);

        problems.ShouldContain(
            problem => (problem.Item == Video.Id || problem.Item == second.Id) && problem.Field == field,
            $"Two items sharing their {field} should be refused. Problems: {string.Join("; ", problems)}");
    }
}
