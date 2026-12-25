using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a next version shares the thumbnail of the one it was drafted from, whose name lies under the earlier version's
/// thumbnails; its publish signs and releases that blob with the type its extension names. A thumbnail whose name has no
/// thumbnail's extension, which only a row changed past the module's rules holds, is signed and released nowhere.
/// </summary>
public class InheritedThumbnailTests
{
    private static readonly DateTimeOffset Start = new(2027, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeBlobUrls urls;

    public InheritedThumbnailTests() => urls = new FakeBlobUrls(time);

    [Fact]
    public async Task A_next_version_releases_the_webp_thumbnail_it_inherited_under_the_earlier_versions_name()
    {
        var first = ReadyToSubmit();
        (first.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        var thumbnail = CourseVersionThumbnailTests.ThumbnailOf(first, ".webp");
        (first.SetThumbnail(thumbnail) is Unit).ShouldBeTrue();
        (first.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (first.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        var next = NextInReview(first);
        store.Stored.AddRange([first, next]);

        var published = await new PublishCourseVersionHandler(
            store,
            store,
            urls,
            new InMemoryBlobWrites(),
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(next.Id, Reviewer), TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        next.Thumbnail.ShouldBe(thumbnail);
        thumbnail.Value.ShouldStartWith($"course-versions/{first.Id.Value:D}/thumbnails/");
        urls.ReadsBesideContent.ShouldBe([(BlobName.From(thumbnail.Value), BlobUrlLifetime.From(BlobUrlLifetime.Maximum), BlobReadHeaders.Attachment("image/webp"))]);
        var released = store.Published.OfType<CourseThumbnailReleasedV1>().ShouldHaveSingleItem();
        released.CourseVersionId.ShouldBe(next.Id.Value);
        released.Type.ShouldBe(ThumbnailTypeV1.Webp);
    }

    [Fact]
    public async Task A_thumbnail_without_a_thumbnails_extension_is_neither_signed_nor_released_and_the_publish_succeeds()
    {
        var version = ReadyToSubmit();
        (version.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        (version.SetThumbnail(BlobReference.From($"course-versions/{version.Id.Value:D}/thumbnails/{Guid.CreateVersion7():D}.gif")) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        store.Stored.Add(version);

        var published = await new PublishCourseVersionHandler(
            store,
            store,
            urls,
            new InMemoryBlobWrites(),
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        urls.ReadsBesideContent.ShouldBeEmpty();
        store.Published.OfType<CourseThumbnailReleasedV1>().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_thumbnail_without_a_thumbnails_extension_is_read_without_a_preview()
    {
        var version = Draft();
        (version.SetThumbnail(BlobReference.From($"course-versions/{version.Id.Value:D}/thumbnails/{Guid.CreateVersion7():D}.svg")) is Unit).ShouldBeTrue();
        store.Stored.Add(version);

        var handler = new GetCourseVersionHandler(store, urls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        (read is SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs.EditorialCourseVersionDto).ShouldBeTrue(read.IsFailure ? read.Error.Code : string.Empty);
        read.Value.ThumbnailUrl.ShouldBeNull();
        urls.Reads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(".png", ThumbnailType.Png)]
    [InlineData(".jpg", ThumbnailType.Jpeg)]
    [InlineData(".webp", ThumbnailType.Webp)]
    public void A_thumbnails_type_is_read_from_its_extension_whichever_version_issued_it(
        string extension,
        ThumbnailType type)
    {
        var earlier = Draft();

        ThumbnailUploads.TypeOf(CourseVersionThumbnailTests.ThumbnailOf(
            earlier,
            extension)).ShouldBe(Option<ThumbnailType>.Some(type));
    }

    [Theory]
    [InlineData(".gif")]
    [InlineData(".svg")]
    [InlineData(".PNG")]
    public void A_name_without_a_thumbnails_extension_has_no_type(string extension)
    {
        ThumbnailUploads.TypeOf(CourseVersionThumbnailTests.ThumbnailOf(Draft(), extension)).HasValue.ShouldBeFalse();
    }
}
