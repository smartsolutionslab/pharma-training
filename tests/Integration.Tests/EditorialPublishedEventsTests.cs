using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Publishing a course version through the edge announces it on the broker (story E6): once as the course, V3, whose
/// content travels by claim check (docs/adr/0054), for every module, and once as its test, test definition V2, whose
/// questions and solutions travel by claim check, for Assessment; since #553 never as V1, V2 or test definition V1. A
/// refused second publish announces nothing more, and Catalog accepts the real announcement as it accepts a hand-built one.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Catalog")]
[Trait("Module", "Editorial")]
public class EditorialPublishedEventsTests(AspireFixture aspire)
{
    private const string CourseVersionPublishedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV3";
    private const string TestDefinitionPublishedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.TestDefinitionPublishedV2";
    private const string ChapterFilesReleasedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.ChapterFilesReleasedV1";

    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly string[] SolutionProperties = ["questions", "options", "isCorrect"];
    private static readonly byte[] SmallPdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");

    /// <summary>
    /// Counts on queues of the test's own, up to a marker version published after the refused attempt. Editorial sends
    /// the events of one type in the order it commits them, so the marker's announcement comes after any the refused
    /// attempt would have sent.
    /// </summary>
    [Fact]
    public async Task Publishing_a_version_sends_one_course_version_and_one_test_definition_and_publishing_it_again_sends_nothing_more()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var listener = await ListenAsync(client, publisher, connection, channel, cancellationToken);

        var published = await PublishedAsync(client, publisher, cancellationToken);
        using (var again = await StepAsync(client, published.Id, "publish", cancellationToken))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOfAsync(again, cancellationToken)).ShouldBe("editorial.not-in-review");
        }

        var marker = await PublishedAsync(client, publisher, cancellationToken);
        // Service Bus keeps no order between two sends of the outbox, so the marker's message may come before the
        // version's: receive until both have come (docs/adr/0053). A second announcement of the version sent before the
        // marker's would still be among them.
        var courses = await Broker.ReceiveUntilAsync<JsonElement>(
            channel,
            listener.CourseQueue,
            Both(published.Id, marker.Id),
            cancellationToken);
        var tests = await Broker.ReceiveUntilAsync<JsonElement>(
            channel,
            listener.TestQueue,
            Both(published.Id, marker.Id),
            cancellationToken);

        var course = courses.Where(received => VersionOf(received) == published.Id).ShouldHaveSingleItem();
        course.GetProperty("courseId").GetGuid().ShouldBe(published.CourseId);
        course.GetProperty("versionNumber").GetInt32().ShouldBe(1);
        course.GetProperty("validityMonths").GetInt32().ShouldBe(12);
        course.TryGetProperty("chapters", out _).ShouldBeFalse(course.GetRawText());
        course.GetProperty("content").GetProperty("sha256").GetString().ShouldNotBeNullOrWhiteSpace();
        PropertyNamesIn(course).Where(name => SolutionProperties.Contains(
            name,
            StringComparer.OrdinalIgnoreCase)).ShouldBeEmpty(course.GetRawText());

        var test = tests.Where(received => VersionOf(received) == published.Id).ShouldHaveSingleItem();
        test.GetProperty("courseId").GetGuid().ShouldBe(published.CourseId);
        test.GetProperty("passingScorePercent").GetInt32().ShouldBe(80);
        test.GetProperty("maxAttempts").GetInt32().ShouldBe(3);
        test.GetProperty("questions").GetProperty("sha256").GetString().ShouldNotBeNullOrWhiteSpace();
        PropertyNamesIn(test).Where(name => name is "options" or "isCorrect").ShouldBeEmpty(test.GetRawText());
    }

    /// <summary>Editorial's real announcement passes Catalog's consumer, which only hand-built ones had been through.</summary>
    [Fact]
    public async Task A_published_version_reaches_the_catalogue_with_its_chapters()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);

        var published = await PublishedAsync(client, publisher, cancellationToken);

        var version = await WaitUntilReadableAsync(client, published.Id, cancellationToken);
        version.CourseId.ShouldBe(published.CourseId);
        version.VersionNumber.ShouldBe(1);
        version.ValidityMonths.ShouldBe(12);
        var chapter = version.Chapters.ShouldHaveSingleItem();
        chapter.ChapterId.ShouldBe(published.Chapter);
        chapter.Kind.ShouldBe("Text");
    }

    /// <summary>
    /// #41: a version with a PDF chapter also releases the chapter's file, with a read URL Editorial signed on its own
    /// container for fifteen minutes, to be shown inline as a PDF. A version of the test's own is published first, so
    /// Wolverine has declared the exchange, which no queue was bound to before.
    /// </summary>
    [Fact]
    public async Task Publishing_a_version_with_a_pdf_chapter_puts_its_released_files_on_the_broker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await PublishedWithPdfChapterAsync(client, publisher, SmallPdf, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, ChapterFilesReleasedExchange, cancellationToken);
        var queue = await Broker.BindQueueAsync(channel, ChapterFilesReleasedExchange, cancellationToken);

        var signedAfter = TimeProvider.System.GetUtcNow();
        var (versionId, chapterId) = await PublishedWithPdfChapterAsync(client, publisher, SmallPdf, cancellationToken);

        var released = await Broker.ReceiveAsync<JsonElement>(
            channel,
            queue,
            received => VersionOf(received) == versionId,
            cancellationToken);
        var file = released.GetProperty("files").EnumerateArray().ShouldHaveSingleItem();
        file.GetProperty("chapterId").GetGuid().ShouldBe(chapterId);
        file.GetProperty("kind").GetString().ShouldBe("Pdf");
        var readUrl = new Uri(file.GetProperty("readUrl").GetString().ShouldNotBeNull());
        readUrl.AbsolutePath.ShouldContain("/editorial/course-versions/");
        var query = HttpUtility.ParseQueryString(readUrl.Query);
        query["sp"].ShouldBe("r");
        query["rsct"].ShouldBe("application/pdf");
        query["rscd"].ShouldBe("inline");
        query["sig"].ShouldNotBeNullOrWhiteSpace();
        var expiresAt = file.GetProperty("expiresAt").GetDateTimeOffset();
        expiresAt.ShouldBeGreaterThan(signedAfter);
        expiresAt.ShouldBeLessThanOrEqualTo(TimeProvider.System.GetUtcNow().AddMinutes(15));
    }

    /// <summary>
    /// Binds a queue to each of the two exchanges. A version of the listener's own is published first, so Editorial has
    /// sent V3 and test definition V2 and Wolverine has declared their exchanges.
    /// </summary>
    private static async Task<PublishedListener> ListenAsync(
        HttpClient client,
        HttpClient publisher,
        BrokerConnection connection,
        BrokerChannel channel,
        CancellationToken cancellationToken)
    {
        await PublishedAsync(client, publisher, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedExchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, TestDefinitionPublishedExchange, cancellationToken);
        return new PublishedListener(
            await Broker.BindQueueAsync(channel, CourseVersionPublishedExchange, cancellationToken),
            await Broker.BindQueueAsync(channel, TestDefinitionPublishedExchange, cancellationToken));
    }

    private static Guid VersionOf(JsonElement received) => received.GetProperty("courseVersionId").GetGuid();

    /// <summary>True once messages for both versions have been received, in whichever order they came.</summary>
    private static Func<JsonElement, bool> Both(
        Guid first,
        Guid second)
    {
        HashSet<Guid> missing = [first, second];
        return received => missing.Remove(VersionOf(received)) && missing.Count == 0;
    }

    private static Uri CatalogVersionUri(Guid id) => new($"/catalog/course-versions/{id}", UriKind.Relative);

    /// <summary>The version is in the catalogue once Catalog answers it.</summary>
    private static async Task<CatalogVersion> WaitUntilReadableAsync(
        HttpClient client,
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            using var response = await client.GetAsync(CatalogVersionUri(courseVersionId), cancellationToken);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var version = await response.Content.ReadFromJsonAsync<CatalogVersion>(cancellationToken);
                version.ShouldNotBeNull();
                return version;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"GET {CatalogVersionUri(courseVersionId)} still answered {(int)response.StatusCode} {response.StatusCode} after {WaitTimeout.TotalSeconds} s.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    private static List<string> PropertyNamesIn(JsonElement element)
    {
        List<string> names = [];
        Collect(element, names);
        return names;
    }

    private static void Collect(
        JsonElement element,
        List<string> names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                names.Add(property.Name);
                Collect(property.Value, names);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Collect(item, names);
            }
        }
    }

    private sealed record PublishedListener(
        string CourseQueue,
        string TestQueue);

    private sealed record CatalogVersion(
        Guid CourseVersionId,
        Guid CourseId,
        int VersionNumber,
        string Title,
        int ValidityMonths,
        IReadOnlyList<CatalogChapter> Chapters);

    private sealed record CatalogChapter(
        Guid ChapterId,
        int Position,
        string Title,
        string Kind);
}
