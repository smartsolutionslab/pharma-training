using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.ListCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// The courses as their current version, a page at a time; #509: each with its description and a read URL on Catalog's
/// own copy of its thumbnail, signed only for the page's versions that have one, after one lookup for the whole page.
/// </summary>
public class ListCoursesTests
{
    private static readonly DateTimeOffset SignedUntil = new(2026, 12, 1, 9, 15, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();

    private readonly IBlobUrls urls = Substitute.For<IBlobUrls>();

    public ListCoursesTests()
    {
        urls.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new BlobUrl(SignedFor(call.Arg<BlobName>()), SignedUntil)));
    }

    [Fact]
    public async Task Courses_are_listed_by_title_a_page_at_a_time_as_their_current_version_with_how_many_there_are()
    {
        var cleo = Guid.CreateVersion7();
        var cleoVersion = Guid.CreateVersion7();
        await PublishedVersions.PublishAsync(store, cleo, cleoVersion, 4, "Cleo", "Was Cleo lehrt.");
        await PublishedVersions.PublishAsync(store, Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Ada");
        await PublishedVersions.PublishAsync(store, Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Bea");

        var listed = await Handler().HandleAsync(
            new ListCourses(PageOf(2), PageSizeOf(2)),
            TestContext.Current.CancellationToken);

        var expected = new CatalogCourseDto(
            cleo,
            cleoVersion,
            4,
            "Cleo",
            24,
            "Was Cleo lehrt.",
            null);
        var page = listed.Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>();
        page.Items.ShouldHaveSingleItem().ShouldBe(expected);
        page.TotalCount.ShouldBe(3);
        page.Page.ShouldBe(2);
        page.PageSize.ShouldBe(2);
    }

    [Fact]
    public async Task Without_courses_the_first_page_is_empty_and_no_thumbnail_is_looked_up_or_signed()
    {
        var listed = await Handler().HandleAsync(
            new ListCourses(Page.First, PageSize.Default),
            TestContext.Current.CancellationToken);

        var page = listed.Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>();
        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(0);
        page.Page.ShouldBe(Page.First.Value);
        page.PageSize.ShouldBe(PageSize.Default.Value);
        store.ThumbnailQueries.ShouldBe(0);
        urls.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_course_is_listed_with_its_current_versions_description_or_none()
    {
        var described = await PublishedAsync("Ada", "Hygiene in der Apotheke:\nHände, Flächen, Geräte.");
        var bare = await PublishedAsync("Bea");

        var items = (await Handler().HandleAsync(
            new ListCourses(Page.First, PageSize.Default),
            TestContext.Current.CancellationToken)).Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>().Items;

        items.Single(item => item.CourseVersionId == described).Description.ShouldBe("Hygiene in der Apotheke:\nHände, Flächen, Geräte.");
        items.Single(item => item.CourseVersionId == bare).Description.ShouldBeNull();
    }

    [Fact]
    public async Task A_course_whose_version_has_a_thumbnail_is_listed_with_a_url_signed_for_catalogs_copy_and_one_without_with_none()
    {
        var pictured = await PublishedAsync("Ada");
        var bare = await PublishedAsync("Bea");
        Thumbnail(pictured, ThumbnailType.Png);

        var items = (await Handler().HandleAsync(
            new ListCourses(Page.First, PageSize.Default),
            TestContext.Current.CancellationToken)).Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>().Items;

        var name = BlobName.From($"course-versions/{pictured:D}/thumbnail.png");
        items.Single(item => item.CourseVersionId == pictured).ThumbnailUrl.ShouldBe(SignedFor(name));
        items.Single(item => item.CourseVersionId == bare).ThumbnailUrl.ShouldBeNull();
        await urls.Received(1).CreateReadUrlAsync(
            name,
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment("image/png"),
            Arg.Any<CancellationToken>());
        urls.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task The_thumbnails_of_a_page_of_several_courses_are_looked_up_once_and_signed_once_each()
    {
        var ada = await PublishedAsync("Ada");
        var bea = await PublishedAsync("Bea");
        var cleo = await PublishedAsync("Cleo");
        Thumbnail(ada, ThumbnailType.Jpeg);
        Thumbnail(cleo, ThumbnailType.Webp);

        var items = (await Handler().HandleAsync(
            new ListCourses(Page.First, PageSize.Default),
            TestContext.Current.CancellationToken)).Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>().Items;

        items.Count.ShouldBe(3);
        store.ThumbnailQueries.ShouldBe(1);
        urls.ReceivedCalls().Count().ShouldBe(2);
        await urls.Received(1).CreateReadUrlAsync(
            BlobName.From($"course-versions/{ada:D}/thumbnail.jpg"),
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment("image/jpeg"),
            Arg.Any<CancellationToken>());
        await urls.Received(1).CreateReadUrlAsync(
            BlobName.From($"course-versions/{cleo:D}/thumbnail.webp"),
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment("image/webp"),
            Arg.Any<CancellationToken>());
        items.Single(item => item.CourseVersionId == bea).ThumbnailUrl.ShouldBeNull();
    }

    [Fact]
    public async Task A_thumbnail_of_a_course_on_another_page_is_not_signed()
    {
        var ada = await PublishedAsync("Ada");
        var bea = await PublishedAsync("Bea");
        Thumbnail(ada, ThumbnailType.Png);
        Thumbnail(bea, ThumbnailType.Png);

        var items = (await Handler().HandleAsync(
            new ListCourses(PageOf(2), PageSizeOf(1)),
            TestContext.Current.CancellationToken)).Value.ShouldBeOfType<PagedResult<CatalogCourseDto>>().Items;

        items.ShouldHaveSingleItem().CourseVersionId.ShouldBe(bea);
        urls.ReceivedCalls().Count().ShouldBe(1);
        await urls.Received(1).CreateReadUrlAsync(
            BlobName.From($"course-versions/{bea:D}/thumbnail.png"),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>());
    }

    /// <summary>A failure to sign is broken infrastructure, not a refusal: it is thrown, and answers 500 (ADR 0051).</summary>
    [Fact]
    public async Task A_url_that_cannot_be_signed_throws()
    {
        Thumbnail(await PublishedAsync("Ada"), ThumbnailType.Png);
        var outage = new InvalidOperationException("The identity service did not answer.");
        urls.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>()).Returns<BlobUrl>(_ => throw outage);

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => Handler().HandleAsync(
            new ListCourses(Page.First, PageSize.Default),
            TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(outage);
    }

    /// <summary>What the substitute signs for a name: a URL that names it, so a test sees which copy was signed.</summary>
    private static Uri SignedFor(BlobName name) => new($"https://catalog.blob.example/catalog/{name.Value}?sp=r&sig=signed");

    private static Page PageOf(int value) =>
        Page.TryFrom(value, out var page) ? page : throw new InvalidOperationException($"{value} is not a page.");

    private static PageSize PageSizeOf(int value) =>
        PageSize.TryFrom(
            value,
            out var pageSize) ? pageSize : throw new InvalidOperationException($"{value} is not a page size.");

    private ListCoursesHandler Handler() => new(store, urls);

    /// <summary>A course of its own at version 1 under the title; answers the version.</summary>
    private async Task<Guid> PublishedAsync(
        string title,
        string? description = null)
    {
        var version = Guid.CreateVersion7();
        await PublishedVersions.PublishAsync(store, Guid.CreateVersion7(), version, 1, title, description);
        return version;
    }

    /// <summary>A thumbnail Catalog copied and recorded for the version.</summary>
    private void Thumbnail(
        Guid version,
        ThumbnailType type) =>
        store.Thumbnails.Add(CourseVersionThumbnail.Recorded(CourseVersionIdentifier.From(version), type));
}
