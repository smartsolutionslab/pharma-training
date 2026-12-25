using System.Net;
using System.Text;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: the uploads of a course version's thumbnail. The module names each one
/// <c>course-versions/{version}/thumbnails/{guid v7}.png|.jpg|.webp</c>, and a version takes a thumbnail only when its name
/// was issued for the version and the blob uploaded under it is a PNG, JPEG or WebP image of at most 2 MiB, checked as
/// <see cref="ChapterUploads"/> checks a chapter's file: the properties first, then the leading bytes.
/// </summary>
public class ThumbnailUploadsTests
{
    private const long TwoMiB = 2_097_152;

    private static readonly CourseVersionId Version = CourseVersionId.New();

    private static readonly byte[] PngStart = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    private static readonly byte[] JpegStart = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00];

    private static readonly byte[] WebpStart = [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBPVP8 "u8, 0x18, 0x00, 0x00, 0x00];

    private readonly InMemoryStoredBlobs blobs = new();

    public static TheoryData<ThumbnailType, string, string, byte[]> Types { get; } = new()
    {
        { ThumbnailType.Png, ".png", "image/png", PngStart },
        { ThumbnailType.Jpeg, ".jpg", "image/jpeg", JpegStart },
        { ThumbnailType.Webp, ".webp", "image/webp", WebpStart },
    };

    public static TheoryData<string, string, long, bool, bool, string?, string?, string> PropertiesNotAccepted { get; } = new()
    {
        { ".png", "image/png", 1024, false, false, null, null, "a page blob is no upload" },
        { ".png", "image/png", 1024, true, true, null, null, "a server-side copy was not put through the upload URL" },
        { ".png", "image/png", 1024, true, false, "attachment; filename=x.html", null, "the module sets how a file is served, not the uploader" },
        { ".png", "image/png", 1024, true, false, null, "gzip", "a read URL would serve it with an encoding the uploader chose" },
        { ".png", "image/png", 0, true, false, null, null, "an empty blob is no image" },
        { ".png", "image/png", TwoMiB + 1, true, false, null, null, "a thumbnail above 2 MiB" },
        { ".png", "image/jpg", 1024, true, false, null, null, "image/jpg is not a registered type" },
        { ".png", "image/svg+xml", 1024, true, false, null, null, "an SVG is script-capable markup" },
        { ".png", "application/pdf", 1024, true, false, null, null, "a PDF is no image" },
        { ".jpg", "image/png", 1024, true, false, null, null, "a .jpg name takes image/jpeg only" },
    };

    public static TheoryData<string, string, byte[], string> BytesNotAccepted { get; } = new()
    {
        { ".jpg", "image/jpeg", PngStart, "PNG bytes under a .jpg name are no JPEG" },
        { ".png", "image/png", InMemoryStoredBlobs.PdfStart, "a PDF declared as a PNG is no PNG" },
        { ".png", "image/png", "GIF89a\x01\x00\x01\x00\x00\x00"u8.ToArray(), "a GIF declared as a PNG is no PNG" },
        { ".png", "image/png", Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"), "SVG text declared as a PNG is no PNG" },
        { ".webp", "image/webp", [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WAVEfmt "u8], "a RIFF file without WEBP at bytes 8 to 11 is no WebP" },
    };

    [Fact]
    public void A_thumbnail_may_be_up_to_2_mib()
    {
        ThumbnailUploads.MaxBytes.ShouldBe(TwoMiB);
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void An_upload_is_named_under_its_versions_thumbnails_with_a_new_lower_case_guid_v7_and_the_extension_of_its_type(
        ThumbnailType type,
        string extension,
        string contentType,
        byte[] start)
    {
        var name = ThumbnailUploads.NameFor(Version, type).Value;

        name.ShouldStartWith($"course-versions/{Version.Value:D}/thumbnails/");
        name.ShouldEndWith(extension);
        var segments = name.Split('/');
        segments.Length.ShouldBe(4);
        var guid = segments[3][..^extension.Length];
        Guid.TryParseExact(guid, "D", out var parsed).ShouldBeTrue(name);
        parsed.Version.ShouldBe(7);
        guid.ShouldBe(guid.ToLowerInvariant());
        ThumbnailUploads.ContentTypeOf(type).ShouldBe(contentType);
        start.ShouldNotBeEmpty();
    }

    [Fact]
    public void Every_upload_gets_a_name_of_its_own()
    {
        var first = ThumbnailUploads.NameFor(Version, ThumbnailType.Png);
        var second = ThumbnailUploads.NameFor(Version, ThumbnailType.Png);

        second.ShouldNotBe(first);
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void A_name_issued_for_the_version_answers_its_type(
        ThumbnailType type,
        string extension,
        string contentType,
        byte[] start)
    {
        var name = ThumbnailUploads.NameFor(Version, type);

        var issued = ThumbnailUploads.IsIssuedFor(BlobReference.From(name.Value), Version);

        issued.HasValue.ShouldBeTrue($"{name.Value} ({extension}, {contentType}, {start.Length} bytes) was issued for the version");
        issued.Value.ShouldBe(type);
    }

    [Theory]
    [InlineData("course-versions/{other}/thumbnails/{guid}.png", "another version's")]
    [InlineData("course-versions/{version}/{guid}.pdf", "a chapter's PDF")]
    [InlineData("course-versions/{version}/{guid}.png", "missing the thumbnails segment")]
    [InlineData("course-versions/{version}/thumbnails/{upper}.png", "a guid in upper case, which NameFor never writes")]
    [InlineData("course-versions/{version}/thumbnails/{guid}.gif", "a GIF's extension")]
    [InlineData("course-versions/{version}/thumbnails/{guid}.svg", "an SVG's extension")]
    [InlineData("course-versions/{version}/thumbnails/{guid}.jpeg", "an extension NameFor never writes")]
    [InlineData("course-versions/{version}/thumbnails/{guid}.PNG", "the extension in another case")]
    [InlineData("course-versions/{version}/thumbnails/{guid}.png.exe", "an extension after the extension")]
    [InlineData("course-versions/{version}/thumbnails/extra/{guid}.png", "an extra segment")]
    [InlineData("course-versions/{version}/thumbnails/handout.png", "a file name instead of the guid")]
    [InlineData("course-versions/{version}/thumbnails/{n}.png", "a guid in another format")]
    [InlineData("other/course-versions/{version}/thumbnails/{guid}.png", "a segment before the prefix")]
    [InlineData("https:/blobs.example/editorial/course-versions/{version}/thumbnails/{guid}.png", "a URL with its scheme (a real one, with '://', is no blob reference at all)")]
    public void A_name_not_issued_for_the_version_answers_no_type(
        string pattern,
        string because)
    {
        var guid = Guid.CreateVersion7();
        var own = $"course-versions/{Version.Value:D}/thumbnails/{guid:D}.png";
        var name = pattern
            .Replace("{other}", CourseVersionId.New().Value.ToString("D"), StringComparison.Ordinal)
            .Replace("{version}", Version.Value.ToString("D"), StringComparison.Ordinal)
            .Replace("{guid}", guid.ToString("D"), StringComparison.Ordinal)
            .Replace("{upper}", guid.ToString("D").ToUpperInvariant(), StringComparison.Ordinal)
            .Replace("{n}", guid.ToString("N"), StringComparison.Ordinal);

        ThumbnailUploads.IsIssuedFor(
            BlobReference.From(own),
            Version).HasValue.ShouldBeTrue("the name it differs from is the version's own");
        ThumbnailUploads.IsIssuedFor(BlobReference.From(name), Version).HasValue.ShouldBeFalse($"{name} is {because}");
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void A_thumbnail_is_read_as_an_attachment_of_its_types_content_type(
        ThumbnailType type,
        string extension,
        string contentType,
        byte[] start)
    {
        ThumbnailUploads.ReadHeadersFor(type).ShouldBe(
            BlobReadHeaders.Attachment(contentType),
            $"{extension} ({start.Length} bytes) is never served inline (ADR 0002)");
    }

    [Fact]
    public async Task A_name_not_issued_for_the_version_is_an_invalid_thumbnail_file_and_the_storage_is_not_asked()
    {
        var file = $"course-versions/{Version.Value:D}/{Guid.CreateVersion7():D}.pdf";
        blobs.Upload(file, "application/pdf", 1024);

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            accepted.IsFailure ? accepted.Error : null,
            "editorial.invalid-thumbnail-file",
            HttpStatusCode.BadRequest,
            "a chapter's name is no thumbnail's");
        blobs.Lookups.ShouldBe(0);
    }

    [Fact]
    public async Task A_name_issued_but_never_uploaded_is_an_upload_not_found()
    {
        var file = IssuedName(".png");

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            accepted.IsFailure ? accepted.Error : null,
            "editorial.upload-not-found",
            HttpStatusCode.Conflict);
        blobs.StartReads.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(PropertiesNotAccepted))]
    public async Task A_blob_whose_properties_are_not_the_types_is_not_accepted_and_its_bytes_are_not_read(
        string extension,
        string contentType,
        long length,
        bool isBlockBlob,
        bool isCopy,
        string? contentDisposition,
        string? contentEncoding,
        string because)
    {
        var file = IssuedName(extension);
        blobs.Upload(
            file,
            contentType,
            length,
            isBlockBlob: isBlockBlob,
            isCopy: isCopy,
            content: StartFor(extension),
            contentDisposition: contentDisposition,
            contentEncoding: contentEncoding);

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        ShouldNotBeAccepted(accepted, because);
        blobs.StartReads.ShouldBe(0, "what the properties already refuse needs no read of the bytes");
    }

    [Theory]
    [MemberData(nameof(BytesNotAccepted))]
    public async Task A_blob_whose_leading_bytes_are_not_the_types_is_not_accepted_whatever_content_type_it_declares(
        string extension,
        string contentType,
        byte[] content,
        string because)
    {
        var file = IssuedName(extension);
        blobs.Upload(file, contentType, 1024, content: content);

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        ShouldNotBeAccepted(accepted, because);
        blobs.StartReads.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(Types))]
    public async Task An_image_of_exactly_2_mib_whose_leading_bytes_are_its_types_is_accepted_after_reading_its_first_12_bytes(
        ThumbnailType type,
        string extension,
        string contentType,
        byte[] start)
    {
        var file = IssuedName(extension);
        blobs.Upload(file, contentType, TwoMiB, content: start);

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        (accepted is ThumbnailType).ShouldBeTrue(accepted.IsFailure ? $"{type}: {accepted.Error.Code}" : string.Empty);
        blobs.StartReads.ShouldBe(
            1,
            "what the uploader declared is not trusted: the module reads the blob's own leading bytes");
        blobs.ReadCounts.ShouldBe([12]);
    }

    [Theory]
    [InlineData("image/png; charset=x")]
    [InlineData("IMAGE/PNG")]
    public async Task A_content_type_is_compared_without_its_parameters_and_ignoring_case(string contentType)
    {
        var file = IssuedName(".png");
        blobs.Upload(file, contentType, 1024, content: PngStart);

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        (accepted is ThumbnailType).ShouldBeTrue(accepted.IsFailure ? accepted.Error.Code : string.Empty);
    }

    [Fact]
    public async Task A_thumbnail_replaced_after_its_properties_were_checked_is_not_accepted_on_the_new_ones_bytes()
    {
        var file = IssuedName(".png");
        blobs.Upload(file, "image/png", 1024, content: PngStart);
        blobs.AfterNextLookup(() => blobs.Upload(file, "image/png", TwoMiB * 4, content: PngStart));

        var accepted = await ThumbnailUploads.AcceptAsync(
            blobs,
            BlobReference.From(file),
            Version,
            TestContext.Current.CancellationToken);

        ShouldNotBeAccepted(accepted, "the properties checked and the bytes checked must be one version's");
    }

    private static string IssuedName(string extension) => $"course-versions/{Version.Value:D}/thumbnails/{Guid.CreateVersion7():D}{extension}";

    private static byte[] StartFor(string extension) => extension switch
    {
        ".jpg" => JpegStart,
        ".webp" => WebpStart,
        _ => PngStart,
    };

    private static void ShouldNotBeAccepted<TValue>(
        Result<TValue, ApiError> accepted,
        string because)
        where TValue : notnull
    {
        AddFileChapterTests.ShouldBeRefused(
            accepted.IsFailure ? accepted.Error : null,
            "editorial.thumbnail-not-accepted",
            HttpStatusCode.BadRequest,
            because);
        accepted.Error.Message.ShouldBe("The file is not a PNG, JPEG or WebP image of at most 2 MiB.");
    }
}
