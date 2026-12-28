using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Thumbnails;

/// <summary>
/// #509: where Compliance keeps its copy of a version's thumbnail in its own container and how it is read: the name is
/// derived from the version and the type, never generated, so a second copy finds the first; the image is served with
/// its recorded type's content type as an attachment, never inline (docs/adr/0002, docs/adr/0051).
/// </summary>
public class CourseThumbnailsTests
{
    private static readonly CourseVersionIdentifier Version = CourseVersionIdentifier.From(Guid.Parse("0193a1b2-1111-7000-8000-00000000000a"));

    [Theory]
    [InlineData(ThumbnailType.Png, "course-versions/0193a1b2-1111-7000-8000-00000000000a/thumbnail.png")]
    [InlineData(ThumbnailType.Jpeg, "course-versions/0193a1b2-1111-7000-8000-00000000000a/thumbnail.jpg")]
    [InlineData(ThumbnailType.Webp, "course-versions/0193a1b2-1111-7000-8000-00000000000a/thumbnail.webp")]
    public void A_thumbnail_is_named_after_its_version_with_its_types_extension(
        ThumbnailType type,
        string name)
    {
        CourseThumbnails.NameFor(Version, type).ShouldBe(BlobName.From(name));
    }

    [Theory]
    [InlineData(ThumbnailType.Png, "image/png")]
    [InlineData(ThumbnailType.Jpeg, "image/jpeg")]
    [InlineData(ThumbnailType.Webp, "image/webp")]
    public void A_thumbnail_is_read_as_an_attachment_with_its_types_content_type(
        ThumbnailType type,
        string contentType)
    {
        CourseThumbnails.ContentTypeOf(type).ShouldBe(contentType);
        CourseThumbnails.ReadHeadersFor(type).ShouldBe(BlobReadHeaders.Attachment(contentType));
        CourseThumbnails.ReadHeadersFor(type).Disposition.ShouldBe(BlobDisposition.Attachment);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void An_undefined_type_has_no_content_type_name_or_headers(int type)
    {
        Should.Throw<UnreachableException>(() => CourseThumbnails.ContentTypeOf((ThumbnailType)type));
        Should.Throw<UnreachableException>(() => CourseThumbnails.NameFor(Version, (ThumbnailType)type));
        Should.Throw<UnreachableException>(() => CourseThumbnails.ReadHeadersFor((ThumbnailType)type));
    }

    [Theory]
    [InlineData(ThumbnailTypeV1.Png, ThumbnailType.Png)]
    [InlineData(ThumbnailTypeV1.Jpeg, ThumbnailType.Jpeg)]
    [InlineData(ThumbnailTypeV1.Webp, ThumbnailType.Webp)]
    public void Editorials_type_is_compliances_type_of_the_same_name(
        ThumbnailTypeV1 sent,
        ThumbnailType type)
    {
        CourseThumbnails.From(sent).ShouldBe(type);
    }

    [Fact]
    public void An_undefined_type_from_editorial_is_unreachable_since_the_consumer_refused_it_first()
    {
        Should.Throw<UnreachableException>(() => CourseThumbnails.From((ThumbnailTypeV1)0));
    }

    [Theory]
    [InlineData(ThumbnailType.Png, "png", "image/png")]
    [InlineData(ThumbnailType.Webp, "webp", "image/webp")]
    public async Task A_read_url_is_signed_for_the_derived_name_for_fifteen_minutes_as_an_attachment(
        ThumbnailType type,
        string extension,
        string contentType)
    {
        var urls = Substitute.For<IBlobUrls>();
        var signed = new BlobUrl(
            new Uri($"https://compliance.blob.example/compliance/course-versions/{Version.Value:D}/thumbnail.{extension}?sp=r&sig=signed"),
            new DateTimeOffset(2026, 12, 1, 9, 15, 0, TimeSpan.Zero));
        urls.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>()).Returns(signed);

        var url = await urls.SignReadUrlAsync(Version, type, TestContext.Current.CancellationToken);

        url.ShouldBe(signed.Url);
        await urls.Received(1).CreateReadUrlAsync(
            BlobName.From($"course-versions/{Version.Value:D}/thumbnail.{extension}"),
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment(contentType),
            Arg.Any<CancellationToken>());
    }
}
