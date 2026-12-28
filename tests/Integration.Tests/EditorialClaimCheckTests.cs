using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Storage.Blobs;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #547 (docs/adr/0054, spec section 6): a published version's content travels by claim check. A version whose chapters
/// hold far more text than a Service Bus Standard message may carry reaches every consumer of
/// <c>CourseVersionPublishedV3</c> through the broker, in messages bounded by their fields; and a V3 whose read URL
/// expired before Catalog copied the document makes Catalog ask Editorial, whose new release brings the version after
/// all. The messages are read off queues of the test's own, as they travel. #553: every message Editorial sends for such
/// a version fits a Service Bus Standard message, since V1, V2 and test definition V1, which carry the content in the
/// message, are no longer sent.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Assessment")]
[Trait("Module", "Catalog")]
[Trait("Module", "Certification")]
[Trait("Module", "Compliance")]
[Trait("Module", "Editorial")]
[Trait("Module", "Learning")]
public class EditorialClaimCheckTests(AspireFixture aspire)
{
    private const string CourseVersionPublishedV3Exchange = CourseVersionClaimChecks.PublishedType;
    private const string TestDefinitionPublishedV2Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.TestDefinitionPublishedV2";
    private const string CatalogContentRequestedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Catalog.CatalogCourseVersionContentRequestedV1";
    private const string CourseVersionPublishedV1Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV1";
    private const string CourseVersionPublishedV2Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV2";
    private const string TestDefinitionPublishedV1Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.TestDefinitionPublishedV1";

    /// <summary>A Service Bus Standard message's limit (ADR 0053), which the content alone passes.</summary>
    private const int ServiceBusStandardBytes = 256 * 1024;

    /// <summary>The bound the spec pins each claim-check event below (section 3.3).</summary>
    private const int ClaimCheckEventBytes = 16 * 1024;

    private const int TextChapters = 3;
    private const int ChapterTextLength = 120_000;
    private const int Questions = 50;
    private const int OptionsPerQuestion = 10;
    private const int QuestionTextLength = 1_000;
    private const int OptionTextLength = 400;

    private const string LearningChaptersOf = "select count(*) from learning.course_version_chapters where course_version_id = @id";
    private const string CertificationVersionsById = "select count(*) from certification.course_versions where id = @id";
    private const string ComplianceVersionsById = "select count(*) from compliance.course_versions where id = @id";
    private const string AssessmentQuestionsOf = "select count(*) from assessment.test_definition_questions where course_version_id = @id";

    /// <summary>German text, about a third of it outside ASCII, so System.Text.Json's default escaping makes it several times longer.</summary>
    private const string GermanText = "Ärztliche Hände über Öffnungen: größte Sorgfalt, täglich während Übungen. ÄÖÜ äöü ß. ";

    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Expired = TimeSpan.FromMinutes(20);

    /// <summary>How long the test keeps reading Editorial's other exchanges once V3 and test definition V2 arrived, which were committed with them.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_version_with_more_chapter_text_than_a_message_may_carry_reaches_every_consumer_in_messages_below_16_KiB()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var listener = await ListenAsync(editor, publisher, connection, channel, cancellationToken);
        var texts = Enumerable.Range(1, TextChapters).Select(chapter => Filled(
            $"Kapitel {chapter}: ",
            ChapterTextLength)).ToList();
        Encoding.UTF8.GetByteCount(string.Concat(texts)).ShouldBeGreaterThan(
            ServiceBusStandardBytes,
            "the chapters' text alone must not fit a Service Bus Standard message");

        var large = await PublishedLargeAsync(editor, publisher, texts, cancellationToken);

        var course = await ReceiveBodyAsync(channel, listener.CourseQueue, large.Id, cancellationToken);
        var test = await ReceiveBodyAsync(channel, listener.TestQueue, large.Id, cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine($"CourseVersionPublishedV3: {course.Length} bytes; TestDefinitionPublishedV2: {test.Length} bytes.");
        course.Length.ShouldBeLessThan(ServiceBusStandardBytes);
        course.Length.ShouldBeLessThan(ClaimCheckEventBytes, Encoding.UTF8.GetString(course));
        test.Length.ShouldBeLessThan(ServiceBusStandardBytes);
        test.Length.ShouldBeLessThan(ClaimCheckEventBytes, Encoding.UTF8.GetString(test));

        var catalogued = await WaitUntilCataloguedAsync(editor, large.Id, cancellationToken);
        catalogued.Chapters.OrderBy(chapter => chapter.Position).Select(chapter => chapter.Text).ShouldBe(texts);
        await WaitUntilCountAsync(
            () => LearningDatabase.CountAsync(aspire, LearningChaptersOf, large.Id, cancellationToken),
            TextChapters,
            $"Learning's chapter structure of {large.Id}",
            cancellationToken);
        await WaitUntilCountAsync(
            () => CertificationDatabase.CountAsync(aspire, CertificationVersionsById, large.Id, cancellationToken),
            1,
            $"Certification's copy of {large.Id}",
            cancellationToken);
        await WaitUntilCountAsync(
            () => ComplianceDatabase.CountAsync(aspire, ComplianceVersionsById, large.Id, cancellationToken),
            1,
            $"Compliance's copy of {large.Id}",
            cancellationToken);

        // Test definition V2 on the transport proves it was sent; Assessment storing every question proves it copied,
        // read and kept the largest document a test definition can be.
        await WaitUntilCountAsync(
            () => AssessmentDatabase.CountAsync(aspire, AssessmentQuestionsOf, large.Id, cancellationToken),
            Questions,
            $"Assessment's questions of {large.Id}",
            cancellationToken);
    }

    /// <summary>
    /// #553: every message Editorial sends for a version whose content passes 256 KiB is below what Service Bus Standard
    /// accepts. The test reads every exchange Editorial may publish to (its topology, docs/adr/0011) that Editorial has
    /// declared by sending to it; an exchange Editorial never sent to holds no message. V1, V2 and test definition V1 carry
    /// the content in the message and are not sent at all.
    /// </summary>
    [Fact]
    public async Task Every_message_editorial_sends_for_a_version_with_more_content_than_a_message_may_carry_is_below_256_KiB_and_none_is_v1_v2_or_test_definition_v1()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var listener = await ListenAsync(editor, publisher, connection, channel, cancellationToken);
        var everything = await ListenToEveryEditorialExchangeAsync(connection, channel, cancellationToken);
        var texts = Enumerable.Range(1, TextChapters).Select(chapter => Filled(
            $"Kapitel {chapter}: ",
            ChapterTextLength)).ToList();

        var large = await PublishedLargeAsync(editor, publisher, texts, cancellationToken);

        await ReceiveBodyAsync(channel, listener.CourseQueue, large.Id, cancellationToken);
        await ReceiveBodyAsync(channel, listener.TestQueue, large.Id, cancellationToken);
        var sent = await DrainAsync(channel, everything, large.Id, cancellationToken);
        var described = string.Join(", ", sent.Select(message => $"{message.Exchange}: {message.Bytes} bytes"));
        TestContext.Current.TestOutputHelper?.WriteLine(described);
        var exchanges = sent.Select(message => message.Exchange).ToList();
        exchanges.ShouldNotContain(CourseVersionPublishedV1Exchange, described);
        exchanges.ShouldNotContain(CourseVersionPublishedV2Exchange, described);
        exchanges.ShouldNotContain(TestDefinitionPublishedV1Exchange, described);
        exchanges.ShouldContain(CourseVersionPublishedV3Exchange, described);
        exchanges.ShouldContain(TestDefinitionPublishedV2Exchange, described);
        sent.ShouldAllBe(message => message.Bytes < ServiceBusStandardBytes, described);
    }

    /// <summary>
    /// The version is published and catalogued, then taken out of Catalog again, its rows and its own copy of the
    /// document, so Catalog holds it no more while Editorial still does. A V3 for it whose read URL expired twenty
    /// minutes ago, sent as Editorial sends it, leaves Catalog nothing to copy: it asks for the content, and Editorial's
    /// new release brings the version back with its chapters.
    /// </summary>
    [Fact]
    public async Task A_version_whose_read_url_expired_before_catalog_copied_it_is_requested_and_arrives_after_all()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CatalogContentRequestedExchange, cancellationToken);
        var courseQueue = await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken);
        var requestQueue = await Broker.BindQueueAsync(channel, CatalogContentRequestedExchange, cancellationToken);

        var published = await PublishedAsync(editor, publisher, cancellationToken);
        var original = JsonSerializer.Deserialize<ReceivedVersion>(
            await ReceiveBodyAsync(channel, courseQueue, published.Id, cancellationToken),
            JsonSerializerOptions.Web);
        original.ShouldNotBeNull();
        (await WaitUntilCataloguedAsync(
            editor,
            published.Id,
            cancellationToken)).Chapters.ShouldHaveSingleItem().ChapterId.ShouldBe(published.Chapter);
        await ForgetInCatalogAsync(published.Id, original.Content.Sha256, cancellationToken);

        var expired = await CourseVersionClaimChecks.SignAsync(
            aspire, BlobNameOf(
                published.Id,
                original.Content.Sha256), TimeProvider.System.GetUtcNow() - Expired, cancellationToken);
        expired.ExpiresAt.ShouldBeLessThan(TimeProvider.System.GetUtcNow());
        var replayed = original with
        {
            Content = new ContentReleaseV1(original.Content.Sha256, expired.Url, expired.ExpiresAt),
            Metadata = new ReceivedMetadata(
                Guid.CreateVersion7(),
                TimeProvider.System.GetUtcNow())
        };
        var messageId = Guid.CreateVersion7();
        await Broker.SendAsync(aspire, CourseVersionPublishedV3Exchange, replayed, messageId, cancellationToken);
        await CatalogDatabase.WaitUntilHandledAsync(aspire, messageId, cancellationToken);

        var request = await Broker.ReceiveAsync<JsonElement>(
            channel,
            requestQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        request.GetProperty("courseVersionId").GetGuid().ShouldBe(published.Id);
        var catalogued = await WaitUntilCataloguedAsync(editor, published.Id, cancellationToken);
        catalogued.CourseId.ShouldBe(published.CourseId);
        catalogued.Chapters.ShouldHaveSingleItem().ChapterId.ShouldBe(published.Chapter);
        catalogued.Chapters.ShouldHaveSingleItem().Text.ShouldNotBeNullOrEmpty();
    }

    private static Guid VersionOf(JsonElement received) => received.GetProperty("courseVersionId").GetGuid();

    private static string BlobNameOf(
        Guid courseVersionId,
        string sha256) => $"course-versions/{courseVersionId:D}/published/content-{sha256}.json";

    private static Uri CatalogVersionUri(Guid id) => new($"/catalog/course-versions/{id}", UriKind.Relative);

    private static Uri VersionPath(
        Guid id,
        string path) => new($"/editorial/course-versions/{id}/{path}", UriKind.Relative);

    /// <summary>The prefix, then German text up to exactly the length.</summary>
    private static string Filled(
        string prefix,
        int length)
    {
        var text = new StringBuilder(prefix, length + GermanText.Length);
        while (text.Length < length)
        {
            text.Append(GermanText);
        }

        return text.ToString(0, length);
    }

    /// <summary>
    /// Binds a queue to V3 and one to the test definition's V2. A version of the listener's own is published first, so
    /// Editorial has sent a test definition V2 and Wolverine has declared its exchange, which no consumer may declare yet.
    /// </summary>
    private static async Task<Listener> ListenAsync(
        HttpClient editor,
        HttpClient publisher,
        BrokerConnection connection,
        BrokerChannel channel,
        CancellationToken cancellationToken)
    {
        await PublishedAsync(editor, publisher, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, TestDefinitionPublishedV2Exchange, cancellationToken);
        return new Listener(
            await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken),
            await Broker.BindQueueAsync(channel, TestDefinitionPublishedV2Exchange, cancellationToken));
    }

    /// <summary>
    /// A new course's first version with the text chapters and a test of <see cref="Questions"/> questions of
    /// <see cref="OptionsPerQuestion"/> options, every text at its maximum length, submitted and approved by the editor
    /// and published by the publisher.
    /// </summary>
    private static async Task<WorkflowDraft> PublishedLargeAsync(
        HttpClient editor,
        HttpClient publisher,
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken)
    {
        var draft = await ReadyToSubmitAsync(editor, cancellationToken);
        await DeleteAsync(editor, VersionPath(draft.Id, $"questions/{draft.Question}"), cancellationToken);
        await ShouldAnswerAsync(
            await editor.PutAsJsonAsync(
                VersionPath(draft.Id, "blueprint"),
                new { questions = Questions, passingScorePercent = 80, validityMonths = 12 },
                cancellationToken),
            HttpStatusCode.OK,
            cancellationToken);
        List<Guid> chapters = [];
        foreach (var (text, index) in texts.Select((text, index) => (text, index)))
        {
            var added = await editor.PostAsJsonAsync(
                VersionPath(draft.Id, "chapters"),
                new { title = $"Kapitel {index + 1}", text },
                cancellationToken);
            chapters.Add(await CreatedAsync(added, cancellationToken));
        }

        await DeleteAsync(editor, VersionPath(draft.Id, $"chapters/{draft.Chapter}"), cancellationToken);
        for (var question = 0; question < Questions; question++)
        {
            var options = Enumerable.Range(0, OptionsPerQuestion)
                .Select(option => new
                {
                    text = Filled($"Frage {question}, Antwort {option}: ", OptionTextLength),
                    correct = option == 0
                })
                .ToArray();
            var body = new
            {
                chapterId = chapters[question % TextChapters],
                text = Filled($"Frage {question}: ", QuestionTextLength),
                type = "SingleChoice",
                options
            };
            var added = await editor.PostAsJsonAsync(VersionPath(draft.Id, "questions"), body, cancellationToken);
            await CreatedAsync(added, cancellationToken);
        }

        await SubmitAsync(editor, draft.Id, cancellationToken);
        await ApproveAllAsync(editor, draft.Id, cancellationToken);
        await PublishAsync(publisher, draft.Id, cancellationToken);
        return draft;
    }

    /// <summary>The ready draft's short chapter and question go, so the version is made of the long ones alone.</summary>
    private static async Task DeleteAsync(
        HttpClient editor,
        Uri path,
        CancellationToken cancellationToken)
    {
        using var deleted = await editor.DeleteAsync(path, cancellationToken);
        deleted.IsSuccessStatusCode.ShouldBeTrue($"DELETE {path} answered {(int)deleted.StatusCode} {await deleted.Content.ReadAsStringAsync(cancellationToken)}");
    }

    private static async Task<Guid> CreatedAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
            return await response.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        }
    }

    private static async Task ShouldAnswerAsync(
        HttpResponseMessage response,
        HttpStatusCode wanted,
        CancellationToken cancellationToken)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(
                wanted,
                $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    /// <summary>The raw body of the first message on the queue for the version, as it travelled; the ones before it are taken off the queue.</summary>
    private static async Task<byte[]> ReceiveBodyAsync(
        BrokerChannel channel,
        string queue,
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        var receiver = channel.ReceiverOf(queue);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var delivery = await receiver.ReceiveMessageAsync(PollInterval, cancellationToken);
            if (delivery is null)
            {
                TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(
                    WaitTimeout,
                    $"No message for {courseVersionId} reached {queue}.");
                continue;
            }

            var body = delivery.Body.ToArray();
            using var document = JsonDocument.Parse(body);
            if (VersionOf(document.RootElement) == courseVersionId) return body;
        }
    }

    /// <summary>The version as Catalog answers it, once it does.</summary>
    private static async Task<CatalogVersion> WaitUntilCataloguedAsync(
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

            TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(
                WaitTimeout,
                $"GET {CatalogVersionUri(courseVersionId)} still answered {(int)response.StatusCode}.");
            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    private static async Task WaitUntilCountAsync(
        Func<Task<long>> count,
        long expected,
        string what,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var counted = await count();
            if (counted == expected) return;

            TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(
                WaitTimeout,
                $"{what} counted {counted}, not {expected}.");
            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>Removes the version from Catalog's tables (its chapters go with it) and Catalog's own copy of its document.</summary>
    private async Task ForgetInCatalogAsync(
        Guid courseVersionId,
        string sha256,
        CancellationToken cancellationToken)
    {
        var database = await aspire.App.GetConnectionStringAsync("catalog-database", cancellationToken)
            ?? throw new InvalidOperationException("Catalog's database has no connection string.");
        await using (var connection = new NpgsqlConnection(database))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                "delete from catalog.course_versions where id = @id",
                connection);
            command.Parameters.AddWithValue("id", courseVersionId);
            (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
        }

        var blobs = await aspire.App.GetConnectionStringAsync("catalog-blobs", cancellationToken)
            ?? throw new InvalidOperationException("catalog-blobs has no connection string.");
        var account = string.Join(
            ';',
            blobs.Split(
                ';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(part => !part.StartsWith(
                    "ContainerName=",
                    StringComparison.OrdinalIgnoreCase)));
        var copy = new BlobServiceClient(account).GetBlobContainerClient("catalog").GetBlobClient($"course-versions/{courseVersionId:D}/content-{sha256}.json");
        (await copy.DeleteIfExistsAsync(cancellationToken: cancellationToken)).Value.ShouldBeTrue("Catalog's own copy of the document was not where its consumer puts it");
    }

    /// <summary>
    /// A subscription of the test's own to every topic Editorial may publish to, as the AppHost derives them from
    /// <see cref="MessagingTopology"/> and declares them (docs/adr/0053).
    /// </summary>
    private static async Task<IReadOnlyList<(string Exchange, string Queue)>> ListenToEveryEditorialExchangeAsync(
        BrokerConnection connection,
        BrokerChannel channel,
        CancellationToken cancellationToken)
    {
        List<(string Exchange, string Queue)> queues = [];
        foreach (var exchange in MessagingTopology.Of("editorial").Published)
        {
            if (await ExistsAsync(connection, exchange, cancellationToken))
            {
                queues.Add((exchange, await Broker.BindQueueAsync(channel, exchange, cancellationToken)));
            }
        }

        return queues;
    }

    /// <summary>Whether the event's topic exists; the AppHost declares one for every event a module publishes (docs/adr/0053).</summary>
    private static async Task<bool> ExistsAsync(
        BrokerConnection connection,
        string exchange,
        CancellationToken cancellationToken) =>
        (await connection.Administration.TopicExistsAsync(Broker.Topic(exchange), cancellationToken)).Value;

    /// <summary>Whether a body is JSON about the version; other tests send bodies that are not JSON through the same topics on purpose.</summary>
    private static bool IsAbout(
        byte[] body,
        Guid courseVersionId)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("courseVersionId", out var version)
                && version.TryGetGuid(out var id)
                && id == courseVersionId;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Every message about the version that reaches one of the queues within <see cref="Settle"/>, with its exchange and its size as it travelled.</summary>
    private static async Task<IReadOnlyList<(string Exchange, int Bytes)>> DrainAsync(
        BrokerChannel channel,
        IReadOnlyList<(string Exchange, string Queue)> queues,
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        List<(string Exchange, int Bytes)> sent = [];
        var started = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(started) < Settle)
        {
            foreach (var (exchange, queue) in queues)
            {
                var receiver = channel.ReceiverOf(queue);
                var delivery = await receiver.ReceiveMessageAsync(TimeSpan.FromMilliseconds(100), cancellationToken);
                while (delivery is not null)
                {
                    var body = delivery.Body.ToArray();
                    if (IsAbout(body, courseVersionId))
                    {
                        sent.Add((exchange, body.Length));
                    }

                    delivery = await receiver.ReceiveMessageAsync(TimeSpan.FromMilliseconds(100), cancellationToken);
                }
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return sent;
    }

    private sealed record Listener(
        string CourseQueue,
        string TestQueue);

    private sealed record ReceivedMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    /// <summary>V3 as it travels, read back so the test can send it again with another claim check.</summary>
    private sealed record ReceivedVersion(
        Guid CourseId,
        Guid CourseVersionId,
        int VersionNumber,
        string Title,
        int ValidityMonths,
        string? Description,
        ContentReleaseV1 Content,
        ReceivedMetadata Metadata);

    private sealed record CatalogChapter(
        Guid ChapterId,
        int Position,
        string Kind,
        string? Text);

    private sealed record CatalogVersion(
        Guid CourseVersionId,
        Guid CourseId,
        IReadOnlyList<CatalogChapter> Chapters);
}
