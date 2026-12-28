using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

public class GetCourseVersionTests
{
    [Fact]
    public async Task An_unknown_id_is_not_found()
    {
        var handler = new GetCourseVersionHandler(new InMemoryCourseVersionStore(), Substitute.For<IBlobUrls>());
        var id = CourseVersionIdentifier.From(Guid.CreateVersion7());

        var unknown = await handler.HandleAsync(new GetCourseVersion(id), TestContext.Current.CancellationToken);

        unknown.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("catalog.course-version-not-found");
        unknown.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.NotFound);
        unknown.Value.ShouldBeAssignableTo<ApiError>().Message.ShouldBe("There is no such course version.");
    }

    [Fact]
    public async Task A_stored_version_is_read_with_its_chapters_in_reading_order_and_without_their_files()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var chapters = await PublishedVersions.PublishAsync(
            store,
            courseId,
            courseVersionId,
            2,
            "Kühlkette in der Apotheke");

        var read = await new GetCourseVersionHandler(store, Substitute.For<IBlobUrls>()).HandleAsync(
            new GetCourseVersion(CourseVersionIdentifier.From(courseVersionId)),
            TestContext.Current.CancellationToken);

        var version = read.Value.ShouldBeOfType<CatalogCourseVersionDto>();
        version.CourseId.ShouldBe(courseId);
        version.CourseVersionId.ShouldBe(courseVersionId);
        version.VersionNumber.ShouldBe(2);
        version.Title.ShouldBe("Kühlkette in der Apotheke");
        version.ValidityMonths.ShouldBe(24);
        version.IsRetired.ShouldBeFalse();
        version.Status.ShouldBe(CatalogCourseVersionStatus.Current);
        version.Description.ShouldBeNull();
        version.ThumbnailUrl.ShouldBeNull();
        var text = chapters.Single(chapter => chapter.Position == 1);
        var video = chapters.Single(chapter => chapter.Position == 2);
        var pdf = chapters.Single(chapter => chapter.Position == 3);
        IReadOnlyList<CatalogChapterDto> expected =
        [
            new CatalogChapterDto(
                text.ChapterId,
                1,
                "Grundlagen",
                CatalogChapterKind.Text,
                null,
                "# Grundlagen\n\nKühlkette **immer** einhalten."),
            new CatalogChapterDto(video.ChapterId, 2, "Lagerung", CatalogChapterKind.Video, 420, null),
            new CatalogChapterDto(pdf.ChapterId, 3, "Checkliste", CatalogChapterKind.Pdf, null, null),
        ];
        version.Chapters.ShouldBe(expected);
        var json = JsonSerializer.Serialize(version, JsonSerializerOptions.Web);
        json.ShouldNotContain("\"file\"");
        json.ShouldNotContain("blobs/");
    }

    [Fact]
    public async Task A_retired_version_is_still_read_and_says_it_is_retired()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        await PublishedVersions.PublishAsync(store, courseId, courseVersionId, 1, "Hygiene");
        await new CourseVersionRetiredV1Consumer(
            store,
            store,
            NullLogger<CourseVersionRetiredV1Consumer>.Instance).HandleAsync(
            CourseVersionEvents.Retired(courseId, courseVersionId),
            TestContext.Current.CancellationToken);

        var read = await new GetCourseVersionHandler(store, Substitute.For<IBlobUrls>()).HandleAsync(
            new GetCourseVersion(CourseVersionIdentifier.From(courseVersionId)),
            TestContext.Current.CancellationToken);

        read.Value.ShouldBeOfType<CatalogCourseVersionDto>().CourseVersionId.ShouldBe(courseVersionId);
        read.Value.ShouldBeOfType<CatalogCourseVersionDto>().IsRetired.ShouldBeTrue();
    }

    [Fact]
    public async Task A_version_without_a_newer_version_of_its_course_reads_as_current()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v1, 1);

        var read = await ReadAsync(store, v1);

        read.Status.ShouldBe(CatalogCourseVersionStatus.Current);
        read.IsRetired.ShouldBeFalse();
    }

    [Fact]
    public async Task A_version_reads_as_superseded_once_a_newer_version_of_its_course_is_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        var v2 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v1, 1);
        await PublishAsync(store, courseId, v2, 2);

        var older = await ReadAsync(store, v1);
        var newer = await ReadAsync(store, v2);

        older.Status.ShouldBe(CatalogCourseVersionStatus.Superseded);
        older.IsRetired.ShouldBeFalse();
        newer.Status.ShouldBe(CatalogCourseVersionStatus.Current);
    }

    [Fact]
    public async Task An_older_version_stored_after_the_newer_reads_as_superseded()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        var v2 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v2, 2);
        await PublishAsync(store, courseId, v1, 1);

        (await ReadAsync(store, v1)).Status.ShouldBe(CatalogCourseVersionStatus.Superseded);
        (await ReadAsync(store, v2)).Status.ShouldBe(CatalogCourseVersionStatus.Current);
    }

    [Fact]
    public async Task A_newer_version_of_another_course_supersedes_nothing()
    {
        var store = new InMemoryCourseVersionStore();
        var v1 = Guid.CreateVersion7();
        await PublishAsync(store, Guid.CreateVersion7(), v1, 1);
        await PublishAsync(store, Guid.CreateVersion7(), Guid.CreateVersion7(), 2);

        (await ReadAsync(store, v1)).Status.ShouldBe(CatalogCourseVersionStatus.Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_retired_version_reads_as_retired_whether_or_not_it_is_superseded(bool superseded)
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v1, 1);
        if (superseded)
        {
            await PublishAsync(store, courseId, Guid.CreateVersion7(), 2);
        }

        await new CourseVersionRetiredV1Consumer(
            store,
            store,
            NullLogger<CourseVersionRetiredV1Consumer>.Instance).HandleAsync(
            CourseVersionEvents.Retired(courseId, v1),
            TestContext.Current.CancellationToken);

        var read = await ReadAsync(store, v1);
        read.Status.ShouldBe(CatalogCourseVersionStatus.Retired);
        read.IsRetired.ShouldBeTrue();
    }

    [Fact]
    public async Task A_superseded_version_stays_superseded_when_the_newer_version_is_retired()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        var v2 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v1, 1);
        await PublishAsync(store, courseId, v2, 2);
        await new CourseVersionRetiredV1Consumer(
            store,
            store,
            NullLogger<CourseVersionRetiredV1Consumer>.Instance).HandleAsync(
            CourseVersionEvents.Retired(courseId, v2),
            TestContext.Current.CancellationToken);

        var older = await ReadAsync(store, v1);
        var newer = await ReadAsync(store, v2);

        older.Status.ShouldBe(CatalogCourseVersionStatus.Superseded);
        older.IsRetired.ShouldBeFalse();
        newer.Status.ShouldBe(CatalogCourseVersionStatus.Retired);
        newer.IsRetired.ShouldBeTrue();
    }

    [Fact]
    public async Task A_version_is_read_with_its_description()
    {
        var store = new InMemoryCourseVersionStore();
        var courseVersionId = Guid.CreateVersion7();
        await PublishedVersions.PublishAsync(
            store,
            Guid.CreateVersion7(),
            courseVersionId,
            1,
            "Hygiene",
            "Hygiene in der Apotheke:\nHände, Flächen, Geräte.");

        var read = await ReadAsync(store, courseVersionId);

        read.Description.ShouldBe("Hygiene in der Apotheke:\nHände, Flächen, Geräte.");
    }

    [Theory]
    [InlineData(ThumbnailType.Png, "png", "image/png")]
    [InlineData(ThumbnailType.Jpeg, "jpg", "image/jpeg")]
    [InlineData(ThumbnailType.Webp, "webp", "image/webp")]
    public async Task A_version_with_a_thumbnail_is_read_with_a_url_signed_for_catalogs_copy_for_fifteen_minutes_as_an_attachment(
        ThumbnailType type,
        string extension,
        string contentType)
    {
        var store = new InMemoryCourseVersionStore();
        var urls = SigningUrls();
        var courseVersionId = Guid.CreateVersion7();
        await PublishAsync(store, Guid.CreateVersion7(), courseVersionId, 1);
        store.Thumbnails.Add(CourseVersionThumbnail.Recorded(CourseVersionIdentifier.From(courseVersionId), type));

        var read = await ReadAsync(store, courseVersionId, urls);

        var name = BlobName.From($"course-versions/{courseVersionId:D}/thumbnail.{extension}");
        read.ThumbnailUrl.ShouldBe(SignedFor(name));
        await urls.Received(1).CreateReadUrlAsync(
            name,
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment(contentType),
            Arg.Any<CancellationToken>());
        urls.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task A_version_without_a_thumbnail_is_read_without_a_url_and_nothing_is_signed()
    {
        var store = new InMemoryCourseVersionStore();
        var urls = SigningUrls();
        var courseVersionId = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        await PublishAsync(store, Guid.CreateVersion7(), courseVersionId, 1);
        store.Thumbnails.Add(CourseVersionThumbnail.Recorded(CourseVersionIdentifier.From(other), ThumbnailType.Png));

        var read = await ReadAsync(store, courseVersionId, urls);

        read.ThumbnailUrl.ShouldBeNull();
        urls.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_superseded_or_retired_version_is_read_with_its_own_thumbnail(bool retired)
    {
        var store = new InMemoryCourseVersionStore();
        var urls = SigningUrls();
        var courseId = Guid.CreateVersion7();
        var v1 = Guid.CreateVersion7();
        await PublishAsync(store, courseId, v1, 1);
        await PublishAsync(store, courseId, Guid.CreateVersion7(), 2);
        if (retired)
        {
            await new CourseVersionRetiredV1Consumer(
                store,
                store,
                NullLogger<CourseVersionRetiredV1Consumer>.Instance).HandleAsync(
                CourseVersionEvents.Retired(courseId, v1),
                TestContext.Current.CancellationToken);
        }

        store.Thumbnails.Add(CourseVersionThumbnail.Recorded(CourseVersionIdentifier.From(v1), ThumbnailType.Png));

        var read = await ReadAsync(store, v1, urls);

        read.Status.ShouldBe(retired ? CatalogCourseVersionStatus.Retired : CatalogCourseVersionStatus.Superseded);
        read.ThumbnailUrl.ShouldBe(SignedFor(BlobName.From($"course-versions/{v1:D}/thumbnail.png")));
    }

    [Fact]
    public async Task An_unknown_version_signs_nothing()
    {
        var urls = SigningUrls();

        var unknown = await new GetCourseVersionHandler(new InMemoryCourseVersionStore(), urls).HandleAsync(
            new GetCourseVersion(CourseVersionIdentifier.From(Guid.CreateVersion7())),
            TestContext.Current.CancellationToken);

        (unknown is ApiError).ShouldBeTrue();
        urls.ReceivedCalls().ShouldBeEmpty();
    }

    /// <summary>A failure to sign is broken infrastructure, not a refusal: it is thrown, and answers 500 (ADR 0051).</summary>
    [Fact]
    public async Task A_url_that_cannot_be_signed_throws()
    {
        var store = new InMemoryCourseVersionStore();
        var urls = Substitute.For<IBlobUrls>();
        var outage = new InvalidOperationException("The identity service did not answer.");
        urls.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>()).Returns<BlobUrl>(_ => throw outage);
        var courseVersionId = Guid.CreateVersion7();
        await PublishAsync(store, Guid.CreateVersion7(), courseVersionId, 1);
        store.Thumbnails.Add(CourseVersionThumbnail.Recorded(
            CourseVersionIdentifier.From(courseVersionId),
            ThumbnailType.Png));

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => ReadAsync(store, courseVersionId, urls));

        thrown.ShouldBeSameAs(outage);
    }

    [Fact]
    public void A_status_travels_by_name()
    {
        var json = JsonSerializer.Serialize(CatalogCourseVersionStatus.Superseded);

        json.ShouldBe("\"Superseded\"");
    }

    [Fact]
    public void A_chapter_kind_travels_by_name()
    {
        var json = JsonSerializer.Serialize(CatalogChapterKind.Video);

        json.ShouldBe("\"Video\"");
    }

    private static async Task PublishAsync(
        InMemoryCourseVersionStore store,
        Guid courseId,
        Guid courseVersionId,
        int versionNumber) =>
        await PublishedVersions.PublishAsync(
            store,
            courseId,
            courseVersionId,
            versionNumber,
            $"Hygiene {versionNumber}");

    private static async Task<CatalogCourseVersionDto> ReadAsync(
        InMemoryCourseVersionStore store,
        Guid courseVersionId,
        IBlobUrls? urls = null)
    {
        var read = await new GetCourseVersionHandler(store, urls ?? Substitute.For<IBlobUrls>()).HandleAsync(
            new GetCourseVersion(CourseVersionIdentifier.From(courseVersionId)),
            TestContext.Current.CancellationToken);
        return read.Value.ShouldBeOfType<CatalogCourseVersionDto>();
    }

    /// <summary>Signs any name with a URL that names it, so a test sees which copy was signed.</summary>
    private static IBlobUrls SigningUrls()
    {
        var urls = Substitute.For<IBlobUrls>();
        urls.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new BlobUrl(
                SignedFor(call.Arg<BlobName>()),
                new DateTimeOffset(2026, 12, 1, 9, 15, 0, TimeSpan.Zero))));
        return urls;
    }

    private static Uri SignedFor(BlobName name) => new($"https://catalog.blob.example/catalog/{name.Value}?sp=r&sig=signed");
}
