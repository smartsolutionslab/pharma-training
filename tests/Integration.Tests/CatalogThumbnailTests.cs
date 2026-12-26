using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #509 across Editorial's real publish: the course's description reaches Catalog in V2, and its thumbnail in the
/// release, which Catalog copies into its own container. Catalog answers both on the version and in the list, the
/// thumbnail as a read URL it signed on its own copy, for fifteen minutes and as an image attachment (ADR 0051,
/// docs/adr/0002); the storage emulator serves that copy, not Editorial's blob.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Catalog")]
[Trait("Module", "Editorial")]
public class CatalogThumbnailTests(AspireFixture aspire)
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    [Fact]
    public async Task A_version_published_in_editorial_with_a_description_is_read_from_the_catalogue_with_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var reader = await aspire.CreateHostClientAsync("developer");

        var published = await PublishedWithDetailsAsync(
            editor,
            publisher,
            "Hygiene in der Apotheke:\nHände, Flächen, Geräte.",
            cancellationToken);

        var version = await WaitUntilAsync(
            reader,
            published.Id,
            read => read.Description is not null,
            "a description",
            cancellationToken);
        version.Description.ShouldBe("Hygiene in der Apotheke:\nHände, Flächen, Geräte.");
    }

    [Fact]
    public async Task A_version_published_in_editorial_with_a_thumbnail_is_answered_with_a_url_on_catalogs_own_copy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var reader = await aspire.CreateHostClientAsync("developer");
        var published = await PublishedWithDetailsAsync(
            editor,
            publisher,
            "Kühlkette vom Wareneingang bis zur Abgabe.",
            cancellationToken);

        var version = await WaitUntilAsync(
            reader,
            published.Id,
            read => read.ThumbnailUrl is not null,
            "a thumbnail URL",
            cancellationToken);
        var signedBefore = TimeProvider.System.GetUtcNow();

        version.Description.ShouldBe("Kühlkette vom Wareneingang bis zur Abgabe.");
        var listed = (await ListedAsync(reader, published.CourseId, cancellationToken)).ShouldHaveSingleItem();
        listed.CourseVersionId.ShouldBe(published.Id);
        listed.Description.ShouldBe("Kühlkette vom Wareneingang bis zur Abgabe.");
        listed.ThumbnailUrl.ShouldNotBeNull();
        await ShouldServeCatalogsCopyAsync(
            version.ThumbnailUrl.ShouldNotBeNull(),
            published.Id,
            signedBefore,
            cancellationToken);
        await ShouldServeCatalogsCopyAsync(listed.ThumbnailUrl, published.Id, signedBefore, cancellationToken);
    }

    [Fact]
    public async Task A_version_published_in_editorial_without_a_thumbnail_is_answered_without_a_url()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var reader = await aspire.CreateHostClientAsync("developer");

        var published = await PublishedAsync(editor, publisher, cancellationToken);

        var version = await WaitUntilAsync(
            reader,
            published.Id,
            read => read.Description is not null,
            "a description",
            cancellationToken);
        version.Description.ShouldBe("Was die Apotheke täglich für saubere Hände tut.");
        version.ThumbnailUrl.ShouldBeNull();
        var listed = (await ListedAsync(reader, published.CourseId, cancellationToken)).ShouldHaveSingleItem();
        listed.ThumbnailUrl.ShouldBeNull();
    }

    private static Uri VersionUri(Guid id) => new($"/catalog/course-versions/{id}", UriKind.Relative);

    private static Uri CoursesUri(int page) => new($"/catalog/courses?page={page}&pageSize=100", UriKind.Relative);

    /// <summary>
    /// The URL reads Catalog's copy straight from the storage emulator, as the learner's browser does: the PNG Editorial
    /// was given, as an image attachment, from Catalog's container, with read permission only, for at most 15 minutes.
    /// </summary>
    private static async Task ShouldServeCatalogsCopyAsync(
        Uri url,
        Guid version,
        DateTimeOffset signedBefore,
        CancellationToken cancellationToken)
    {
        url.AbsolutePath.ShouldEndWith($"/catalog/course-versions/{version:D}/thumbnail.png");
        url.AbsolutePath.ShouldNotContain("/editorial/");
        var query = HttpUtility.ParseQueryString(url.Query);
        query["sp"].ShouldBe("r");
        var expiresAt = DateTimeOffset.Parse(query["se"].ShouldNotBeNull(), CultureInfo.InvariantCulture);
        expiresAt.ShouldBeLessThanOrEqualTo(TimeProvider.System.GetUtcNow().AddMinutes(15).AddSeconds(1));
        expiresAt.ShouldBeGreaterThan(signedBefore);

        using var fetched = await Storage.GetAsync(url, cancellationToken);

        fetched.StatusCode.ShouldBe(HttpStatusCode.OK, await fetched.Content.ReadAsStringAsync(cancellationToken));
        fetched.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/png");
        fetched.Content.Headers.ContentDisposition.ShouldNotBeNull().DispositionType.ShouldBe("attachment");
        (await fetched.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(SmallPng);
    }

    /// <summary>Reads the version from Catalog until it answers what the test waits for: Catalog stores what arrives in its own time.</summary>
    private static async Task<ReadVersion> WaitUntilAsync(
        HttpClient client,
        Guid courseVersionId,
        Func<ReadVersion, bool> arrived,
        string what,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        var last = "nothing";
        while (true)
        {
            using var response = await client.GetAsync(VersionUri(courseVersionId), cancellationToken);
            last = $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}";
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var read = (await response.Content.ReadFromJsonAsync<ReadVersion>(cancellationToken)).ShouldNotBeNull();
                if (arrived(read)) return read;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"GET {VersionUri(courseVersionId)} answered no {what} after {WaitTimeout.TotalSeconds} s; it last answered {last}.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>Every entry of the course in the list, read a page at a time until the pages run out.</summary>
    private static async Task<List<ListedCourse>> ListedAsync(
        HttpClient client,
        Guid courseId,
        CancellationToken cancellationToken)
    {
        List<ListedCourse> found = [];
        for (var page = 1; ; page++)
        {
            var courses = await client.GetFromJsonAsync<CoursePage>(CoursesUri(page), cancellationToken);
            courses.ShouldNotBeNull();
            found.AddRange(courses.Items.Where(course => course.CourseId == courseId));
            if (courses.Items.Count == 0 || page * courses.PageSize >= courses.TotalCount) return found;
        }
    }

    private sealed record ReadVersion(
        Guid CourseId,
        Guid CourseVersionId,
        string Status,
        string? Description,
        Uri? ThumbnailUrl);

    private sealed record ListedCourse(
        Guid CourseId,
        Guid CourseVersionId,
        string? Description,
        Uri? ThumbnailUrl);

    private sealed record CoursePage(
        IReadOnlyList<ListedCourse> Items,
        int TotalCount,
        int Page,
        int PageSize);
}
