using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: an editor asks where to upload a draft's thumbnail: a draft answers a fifteen-minute upload URL for a name the
/// module chose under the version's thumbnails, with the content type of the type asked for and the 2 MiB limit; nothing
/// is stored.
/// </summary>
public class RequestThumbnailUploadTests
{
    private static readonly DateTimeOffset Noon = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider time = new(Noon);
    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeBlobUrls urls;

    public RequestThumbnailUploadTests() => urls = new FakeBlobUrls(time);

    [Theory]
    [InlineData(ThumbnailType.Png, ".png", "image/png")]
    [InlineData(ThumbnailType.Jpeg, ".jpg", "image/jpeg")]
    [InlineData(ThumbnailType.Webp, ".webp", "image/webp")]
    public async Task A_draft_answers_an_upload_url_for_a_name_of_its_own_with_the_content_type_of_the_type_and_2_mib(
        ThumbnailType type,
        string extension,
        string contentType)
    {
        var version = Draft();
        store.Stored.Add(version);

        var answered = await Handler().HandleAsync(
            new RequestThumbnailUpload(version.Id.Value, type),
            TestContext.Current.CancellationToken);

        (answered is EditorialThumbnailUploadDto).ShouldBeTrue(answered.IsFailure ? answered.Error.Code : string.Empty);
        var upload = answered.Value;
        upload.BlobName.ShouldStartWith($"course-versions/{version.Id.Value:D}/thumbnails/");
        upload.BlobName.ShouldEndWith(extension);
        var (name, lifetime) = urls.Uploads.ShouldHaveSingleItem();
        name.Value.ShouldBe(upload.BlobName);
        lifetime.ShouldBe(BlobUrlLifetime.From(BlobUrlLifetime.Maximum));
        var expected = new EditorialThumbnailUploadDto(
            upload.BlobName,
            urls.UrlFor(name, lifetime, "c").Url,
            Noon.AddMinutes(15),
            contentType,
            2_097_152L);
        upload.ShouldBe(expected);
        urls.Reads.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task Two_requests_get_two_names()
    {
        var version = Draft();
        store.Stored.Add(version);

        var first = await Handler().HandleAsync(
            new RequestThumbnailUpload(version.Id.Value, ThumbnailType.Png),
            TestContext.Current.CancellationToken);
        var second = await Handler().HandleAsync(
            new RequestThumbnailUpload(version.Id.Value, ThumbnailType.Png),
            TestContext.Current.CancellationToken);

        second.Value.BlobName.ShouldNotBe(first.Value.BlobName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public async Task A_type_that_is_not_png_jpeg_or_webp_is_refused_and_nothing_is_signed(int type)
    {
        var version = Draft();
        store.Stored.Add(version);

        var answered = await Handler().HandleAsync(
            new RequestThumbnailUpload(version.Id.Value, (ThumbnailType)type),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            answered.IsFailure ? answered.Error : null,
            "editorial.invalid-thumbnail-type",
            HttpStatusCode.BadRequest);
        urls.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_version_that_does_not_exist_and_the_empty_guid_are_not_found_and_nothing_is_signed()
    {
        var unknown = await Handler().HandleAsync(
            new RequestThumbnailUpload(Guid.CreateVersion7(), ThumbnailType.Png),
            TestContext.Current.CancellationToken);
        var empty = await Handler().HandleAsync(
            new RequestThumbnailUpload(Guid.Empty, ThumbnailType.Png),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            unknown.IsFailure ? unknown.Error : null,
            "editorial.course-version-not-found",
            HttpStatusCode.NotFound);
        AddFileChapterTests.ShouldBeRefused(
            empty.IsFailure ? empty.Error : null,
            "editorial.course-version-not-found",
            HttpStatusCode.NotFound);
        urls.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_version_in_review_or_published_gets_no_upload_url()
    {
        var inReview = InReview();
        var published = Published();
        store.Stored.AddRange([inReview, published]);

        foreach (var version in new[] { inReview, published })
        {
            var answered = await Handler().HandleAsync(
                new RequestThumbnailUpload(version.Id.Value, ThumbnailType.Png),
                TestContext.Current.CancellationToken);

            AddFileChapterTests.ShouldBeRefused(
                answered.IsFailure ? answered.Error : null,
                "editorial.not-a-draft",
                HttpStatusCode.Conflict,
                $"a version {version.Status} gets no upload url");
        }

        urls.Uploads.ShouldBeEmpty();
    }

    private RequestThumbnailUploadHandler Handler() => new(store, urls);
}
