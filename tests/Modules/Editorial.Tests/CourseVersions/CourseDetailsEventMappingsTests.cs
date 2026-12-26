using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a version's thumbnail is released on its own, <see cref="CourseThumbnailReleasedV1"/>, with the read URL
/// Editorial signed.
/// </summary>
public class CourseDetailsEventMappingsTests
{
    private static readonly DateTimeOffset ExpiresAt = new(2027, 4, 1, 10, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(".png", ThumbnailTypeV1.Png)]
    [InlineData(".jpg", ThumbnailTypeV1.Jpeg)]
    [InlineData(".webp", ThumbnailTypeV1.Webp)]
    public void A_thumbnail_is_released_with_the_type_its_name_ends_in_the_signed_url_and_its_expiry(
        string extension,
        ThumbnailTypeV1 type)
    {
        var version = Draft();
        var thumbnail = CourseVersionThumbnailTests.ThumbnailOf(version, extension);
        (version.SetThumbnail(thumbnail) is Unit).ShouldBeTrue();
        var url = new BlobUrl(new Uri($"https://blobs.example/editorial/{thumbnail.Value}?sp=r&sig=fake"), ExpiresAt);

        var released = version.ToCourseThumbnailReleasedV1(url);

        released.CourseVersionId.ShouldBe(version.Id.Value);
        released.Type.ShouldBe(type);
        released.ReadUrl.ShouldBe(url.Url);
        released.ExpiresAt.ShouldBe(ExpiresAt);
    }
}
