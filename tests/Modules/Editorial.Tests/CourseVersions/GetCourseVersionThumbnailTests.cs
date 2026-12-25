using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a version is read with a fifteen-minute read URL on its thumbnail, signed as an attachment of the thumbnail's
/// type, so the editor's form shows a preview; a version without one answers no URL and signs nothing.
/// </summary>
public class GetCourseVersionThumbnailTests
{
    private static readonly DateTimeOffset Noon = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider time = new(Noon);
    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeBlobUrls urls;

    public GetCourseVersionThumbnailTests() => urls = new FakeBlobUrls(time);

    [Theory]
    [InlineData(".png", "image/png")]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData(".webp", "image/webp")]
    public async Task A_version_with_a_thumbnail_answers_a_fifteen_minute_attachment_url_of_its_type(
        string extension,
        string contentType)
    {
        var version = Draft();
        var thumbnail = CourseVersionThumbnailTests.ThumbnailOf(version, extension);
        (version.SetThumbnail(thumbnail) is Unit).ShouldBeTrue();
        store.Stored.Add(version);

        var handler = new GetCourseVersionHandler(store, urls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        (read is SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs.EditorialCourseVersionDto).ShouldBeTrue(read.IsFailure ? read.Error.Code : string.Empty);
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);
        var name = BlobName.From(thumbnail.Value);
        urls.Reads.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment(contentType))]);
        urls.Uploads.ShouldBeEmpty();
        read.Value.ThumbnailUrl.ShouldBe(urls.UrlFor(name, lifetime, "r").Url);
    }

    [Fact]
    public async Task A_version_without_a_thumbnail_answers_no_url_and_signs_nothing()
    {
        var version = Draft();
        store.Stored.Add(version);

        var handler = new GetCourseVersionHandler(store, urls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        (read is SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs.EditorialCourseVersionDto).ShouldBeTrue(read.IsFailure ? read.Error.Code : string.Empty);
        read.Value.ThumbnailUrl.ShouldBeNull();
        urls.Reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_version_signs_nothing()
    {
        var handler = new GetCourseVersionHandler(store, urls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(Guid.CreateVersion7()),
            TestContext.Current.CancellationToken);

        (read is ApiError).ShouldBeTrue();
        urls.Reads.ShouldBeEmpty();
    }
}
