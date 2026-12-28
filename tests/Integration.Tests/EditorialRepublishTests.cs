using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Republishing Editorial's course-version events (#189): a queue bound after a version went out receives, once an
/// editor republishes, the version (V3), its test definition (test definition V2) and its retirement, with the payload
/// they were first announced with and under new event identifiers, and since #553 never V1, V2 or test definition V1; the consumers that already hold them keep one copy however often it runs; and
/// one run goes at a time.
/// The database is shared with the other tests, so every queue is read for the test's own versions only.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Catalog")]
[Trait("Module", "Certification")]
[Trait("Module", "Compliance")]
[Trait("Module", "Editorial")]
[Trait("Module", "Learning")]
public class EditorialRepublishTests(AspireFixture aspire)
{
    // #547: Catalog, Learning, Certification and Compliance take the version from V3, Assessment's test definition goes by claim check in V2.
    // #553: they are all Editorial sends of a published version; V1, V2 and test definition V1 are no longer sent.
    private const string CourseVersionPublishedV3Exchange = CourseVersionClaimChecks.PublishedType;
    private const string TestDefinitionPublishedV2Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.TestDefinitionPublishedV2";

    private const string CourseVersionRetiredExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionRetiredV1";

    private const string ComplianceVersionsById = "select count(*) from compliance.course_versions where id = @id";
    private const string ComplianceRetirementsById = "select count(*) from compliance.course_version_retirements where id = @id";
    private const string LearningVersionsById = "select count(*) from learning.course_versions where id = @id";
    private const string CatalogVersionsById = "select count(*) from catalog.course_versions where id = @id";
    private const string CertificationVersionsById = "select count(*) from certification.course_versions where id = @id";
    private const string CatalogRetirementsById = "select count(*) from catalog.course_version_retirements where course_version_id = @id";
    private const string DeadLettersById = "select count(*) from wolverine.wolverine_dead_letters where id = @id";

    private static readonly Uri Republish = new("/editorial/course-versions/republish", UriKind.Relative);

    /// <summary>
    /// Version 1 is published, superseded by version 2 and retired before any queue of the test's is bound, so only the
    /// republish can bring them. There is no order asserted across queues: each event type has an exchange of its own.
    /// </summary>
    [Fact]
    public async Task A_queue_bound_after_a_version_was_published_and_retired_receives_the_version_its_test_definition_and_the_retirement_once_republished()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        var first = await PublishedAsync(client, publisher, cancellationToken);
        var second = await SupersedeAsync(client, publisher, first.Id, cancellationToken);
        await RetireAsync(client, first.Id, cancellationToken);

        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, TestDefinitionPublishedV2Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionRetiredExchange, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var courseQueue = await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken);
        var testQueue = await Broker.BindQueueAsync(channel, TestDefinitionPublishedV2Exchange, cancellationToken);
        var retiredQueue = await Broker.BindQueueAsync(channel, CourseVersionRetiredExchange, cancellationToken);

        var counts = await RepublishAsync(client, cancellationToken);

        counts.CourseVersions.ShouldBeGreaterThanOrEqualTo(2);
        counts.TestDefinitions.ShouldBeGreaterThanOrEqualTo(2);
        counts.Retirements.ShouldBeGreaterThanOrEqualTo(1);

        var courses = await ReceiveBothAsync(channel, courseQueue, first.Id, second.Id, cancellationToken);
        var firstCourse = courses.Where(received => VersionOf(received) == first.Id).ShouldHaveSingleItem();
        firstCourse.GetProperty("courseId").GetGuid().ShouldBe(first.CourseId);
        firstCourse.GetProperty("versionNumber").GetInt32().ShouldBe(1);
        (await ChapterIdsOfAsync(firstCourse, cancellationToken)).ShouldBe([first.Chapter]);
        var secondCourse = courses.Where(received => VersionOf(received) == second.Id).ShouldHaveSingleItem();
        secondCourse.GetProperty("courseId").GetGuid().ShouldBe(first.CourseId);
        secondCourse.GetProperty("versionNumber").GetInt32().ShouldBe(2);
        (await ChapterIdsOfAsync(secondCourse, cancellationToken)).ShouldBe(second.Chapters);

        var tests = await ReceiveBothAsync(channel, testQueue, first.Id, second.Id, cancellationToken);
        var firstTest = tests.Where(received => VersionOf(received) == first.Id).ShouldHaveSingleItem();
        firstTest.GetProperty("courseId").GetGuid().ShouldBe(first.CourseId);
        (await QuestionIdsOfAsync(firstTest, cancellationToken)).ShouldBe([first.Question]);
        var secondTest = tests.Where(received => VersionOf(received) == second.Id).ShouldHaveSingleItem();
        secondTest.GetProperty("courseId").GetGuid().ShouldBe(first.CourseId);
        (await QuestionIdsOfAsync(secondTest, cancellationToken)).ShouldBe(second.Questions);

        // A version retired after the republish is a marker: its retirement reaches the queue after every republished one.
        var marker = await PublishedAsync(client, publisher, cancellationToken);
        await RetireAsync(client, marker.Id, cancellationToken);
        var retirements = await Broker.ReceiveUntilAsync<JsonElement>(
            channel,
            retiredQueue,
            received => VersionOf(received) == marker.Id,
            cancellationToken);
        retirements.Where(received => VersionOf(received) == first.Id).ShouldHaveSingleItem().GetProperty("courseId").GetGuid().ShouldBe(first.CourseId);
        retirements.Where(received => VersionOf(received) == second.Id).ShouldBeEmpty();
    }

    /// <summary>
    /// One queue is bound before the version is retired and catches the original retirement; the second is bound once it
    /// is routed, so it catches only what the republish sends. V3 and test definition V2 differ by their fresh read URL
    /// alone (the claim-check test below); since #553 no event of a published version goes out exactly as it first did.
    /// </summary>
    [Fact]
    public async Task The_republished_retirement_carries_what_was_announced_under_a_new_event_identifier()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // A version published first, so Editorial has sent V3 and test definition V2 and Wolverine has declared their exchanges.
        await PublishedAsync(client, publisher, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, TestDefinitionPublishedV2Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionRetiredExchange, cancellationToken);
        var originalRetiredQueue = await Broker.BindQueueAsync(
            channel,
            CourseVersionRetiredExchange,
            cancellationToken);

        var published = await PublishedAsync(client, publisher, cancellationToken);
        await RetireAsync(client, published.Id, cancellationToken);
        var originalRetired = await Broker.ReceiveAsync<JsonElement>(
            channel,
            originalRetiredQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        var republishedRetiredQueue = await Broker.BindQueueAsync(
            channel,
            CourseVersionRetiredExchange,
            cancellationToken);

        await RepublishAsync(client, cancellationToken);

        var republishedRetired = await Broker.ReceiveAsync<JsonElement>(
            channel,
            republishedRetiredQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        ShouldCarryTheSamePayloadUnderANewIdentifier(originalRetired, republishedRetired);
    }

    /// <summary>
    /// The second run's events are read off queues of the test's own under the message-id Wolverine gave them, which is
    /// the envelope id each consumer's inbox stores, so the test waits until Compliance, Learning and Catalog handled
    /// exactly them.
    /// </summary>
    [Fact]
    public async Task Republishing_twice_leaves_one_copy_of_the_version_and_one_retirement_in_compliance_learning_and_catalog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        var published = await PublishedAsync(client, publisher, cancellationToken);
        await RetireAsync(client, published.Id, cancellationToken);

        await RepublishAsync(client, cancellationToken);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionRetiredExchange, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var courseQueue = await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken);
        var retiredQueue = await Broker.BindQueueAsync(channel, CourseVersionRetiredExchange, cancellationToken);
        await RepublishAsync(client, cancellationToken);

        var (courseMessage, _) = await Broker.ReceiveWithMessageIdAsync(
            channel,
            courseQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        var (retiredMessage, _) = await Broker.ReceiveWithMessageIdAsync(
            channel,
            retiredQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        await ComplianceDatabase.WaitUntilHandledAsync(aspire, courseMessage, cancellationToken);
        await ComplianceDatabase.WaitUntilHandledAsync(aspire, retiredMessage, cancellationToken);
        await LearningDatabase.WaitUntilHandledAsync(aspire, courseMessage, cancellationToken);
        await CatalogDatabase.WaitUntilHandledAsync(aspire, courseMessage, cancellationToken);
        await CatalogDatabase.WaitUntilHandledAsync(aspire, retiredMessage, cancellationToken);
        await CertificationDatabase.WaitUntilHandledAsync(aspire, courseMessage, cancellationToken);

        (await ComplianceDatabase.CountAsync(
            aspire,
            ComplianceVersionsById,
            published.Id,
            cancellationToken)).ShouldBe(1);
        (await ComplianceDatabase.CountAsync(
            aspire,
            ComplianceRetirementsById,
            published.Id,
            cancellationToken)).ShouldBe(1);
        (await LearningDatabase.CountAsync(aspire, LearningVersionsById, published.Id, cancellationToken)).ShouldBe(1);
        (await CatalogDatabase.CountAsync(aspire, CatalogVersionsById, published.Id, cancellationToken)).ShouldBe(1);
        (await CatalogDatabase.CountAsync(aspire, CatalogRetirementsById, published.Id, cancellationToken)).ShouldBe(1);
        (await CertificationDatabase.CountAsync(
            aspire,
            CertificationVersionsById,
            published.Id,
            cancellationToken)).ShouldBe(1);
        (await ComplianceDatabase.CountAsync(aspire, DeadLettersById, courseMessage, cancellationToken)).ShouldBe(0);
        (await ComplianceDatabase.CountAsync(aspire, DeadLettersById, retiredMessage, cancellationToken)).ShouldBe(0);
        (await LearningDatabase.CountAsync(aspire, DeadLettersById, courseMessage, cancellationToken)).ShouldBe(0);
        (await CatalogDatabase.CountAsync(aspire, DeadLettersById, courseMessage, cancellationToken)).ShouldBe(0);
        (await CatalogDatabase.CountAsync(aspire, DeadLettersById, retiredMessage, cancellationToken)).ShouldBe(0);
        (await CertificationDatabase.CountAsync(aspire, DeadLettersById, courseMessage, cancellationToken)).ShouldBe(0);
    }

    /// <summary>
    /// #547 (docs/adr/0054): a republish sends <c>CourseVersionPublishedV3</c> and <c>TestDefinitionPublishedV2</c> again
    /// for a published version, each with the claim check on the same document, its hash unchanged, and a read URL signed
    /// afresh by the run, which serves that document. The first pair of queues catches the originals; the second, bound
    /// once they are routed, only what the republish sends.
    /// </summary>
    [Fact]
    public async Task A_republish_sends_the_version_and_its_test_definition_by_claim_check_with_the_same_hash_and_a_fresh_url()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // A version published first, so Editorial has sent a test definition V2 and Wolverine has declared its exchange.
        await PublishedAsync(client, publisher, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, TestDefinitionPublishedV2Exchange, cancellationToken);
        var originalCourseQueue = await Broker.BindQueueAsync(
            channel,
            CourseVersionPublishedV3Exchange,
            cancellationToken);
        var originalTestQueue = await Broker.BindQueueAsync(
            channel,
            TestDefinitionPublishedV2Exchange,
            cancellationToken);

        var published = await PublishedAsync(client, publisher, cancellationToken);
        var originalCourse = await Broker.ReceiveAsync<JsonElement>(
            channel,
            originalCourseQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        var originalTest = await Broker.ReceiveAsync<JsonElement>(
            channel,
            originalTestQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        var republishedCourseQueue = await Broker.BindQueueAsync(
            channel,
            CourseVersionPublishedV3Exchange,
            cancellationToken);
        var republishedTestQueue = await Broker.BindQueueAsync(
            channel,
            TestDefinitionPublishedV2Exchange,
            cancellationToken);

        var republishedAt = TimeProvider.System.GetUtcNow();
        await RepublishAsync(client, cancellationToken);

        var republishedCourse = await Broker.ReceiveAsync<JsonElement>(
            channel,
            republishedCourseQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        var republishedTest = await Broker.ReceiveAsync<JsonElement>(
            channel,
            republishedTestQueue,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        await ShouldCarryTheSameDocumentUnderAFreshUrlAsync(
            originalCourse,
            republishedCourse,
            "content",
            republishedAt,
            cancellationToken);
        await ShouldCarryTheSameDocumentUnderAFreshUrlAsync(
            originalTest,
            republishedTest,
            "questions",
            republishedAt,
            cancellationToken);
    }

    /// <summary>
    /// One run at a time (ADR 0019): while the test holds the run's advisory lock as another run would, a republish is
    /// refused as running at once; once the lock is released, the next run goes through.
    /// </summary>
    [Fact]
    public async Task A_republish_while_another_run_holds_the_lock_answers_409_republish_running()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);

        await using (await EditorialDatabase.HoldRepublishLockAsync(connectionString, cancellationToken))
        {
            using var refused = await client.PostAsync(Republish, null, cancellationToken);
            var body = await refused.Content.ReadAsStringAsync(cancellationToken);

            refused.StatusCode.ShouldBe(
                HttpStatusCode.Conflict,
                $"POST {Republish} answered {(int)refused.StatusCode} {body}");
            using var problem = JsonDocument.Parse(body);
            problem.RootElement.GetProperty("code").GetString().ShouldBe("editorial.republish-running");
            problem.RootElement.GetProperty("title").GetString().ShouldBe(ErrorCodeCatalog.MessageOf("editorial.republish-running"));
        }

        await RepublishAsync(client, cancellationToken);
    }

    /// <summary>
    /// A run whose release fails leaves nothing held (ADR 0019): the test takes the lock through
    /// <see cref="EditorialRepublishLock"/> on a context and a connection pool of its own, as a run's scope would, and
    /// leaves the session in a failed transaction EF Core does not know of, so the run's rollback is skipped and its
    /// unlock fails. Disposing the lock still frees it at once, not when the pool prunes the connection minutes later,
    /// so the next republish, from the service's own pool, goes through.
    /// </summary>
    [Fact]
    public async Task A_run_whose_release_fails_leaves_the_lock_free_for_the_next_run()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var options = new DbContextOptionsBuilder<EditorialDbContext>().UseNpgsql(connectionString).Options;
        await using var context = new EditorialDbContext(options, NoReactions.Dependencies());

        var logger = new FakeLogger<EditorialRepublishLock>();

        var taken = await new EditorialRepublishLock(context, logger).TryTakeAsync(cancellationToken);
        taken.ShouldNotBeNull("no other run may hold the republish's lock while this test takes it");
        await context.Database.ExecuteSqlRawAsync("BEGIN", cancellationToken);
        await Should.ThrowAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
            "SELECT 1 / 0",
            cancellationToken));
        Exception? released = null;
        try
        {
            await taken.DisposeAsync();
        }
        catch (PostgresException exception)
        {
            released = exception;
        }

        await EditorialDatabase.WaitUntilRepublishLockIsFreeAsync(connectionString, cancellationToken);
        await RepublishAsync(client, cancellationToken);
        released.ShouldBeNull("a failed release is logged, never thrown out of the run's dispose");
        logger.Collector.GetSnapshot().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    /// <summary>
    /// A run that leaves its context's connection open (#357's review): closing the lock's hold of it leaves it open,
    /// so the context still points at the run's own session and is not pointed back at the pool, which would throw on an
    /// open connection. Disposing the lock unlocks on that session and throws nothing; disposing the context ends it.
    /// </summary>
    [Fact]
    public async Task A_run_that_leaves_its_connection_open_releases_the_lock_without_throwing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var options = new DbContextOptionsBuilder<EditorialDbContext>().UseNpgsql(connectionString).Options;
        var logger = new FakeLogger<EditorialRepublishLock>();
        Exception? released = null;
        await using (var context = new EditorialDbContext(options, NoReactions.Dependencies()))
        {
            var taken = await new EditorialRepublishLock(context, logger).TryTakeAsync(cancellationToken);
            taken.ShouldNotBeNull("no other run may hold the republish's lock while this test takes it");
            await context.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                await taken.DisposeAsync();
            }
            catch (InvalidOperationException exception)
            {
                released = exception;
            }

            await EditorialDatabase.WaitUntilRepublishLockIsFreeAsync(connectionString, cancellationToken);
        }

        released.ShouldBeNull("a connection the run left open stays on its session, never repointed while open");
        logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    /// <summary>
    /// A release that fails with something other than a database error (#357's review), here a timeout of the unlock's
    /// command, is logged as a warning and never thrown out of the run's dispose, as a failed release is: closing the
    /// session, which follows, frees the lock.
    /// </summary>
    [Fact]
    public async Task A_run_whose_unlock_times_out_logs_it_and_leaves_the_lock_free()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var options = new DbContextOptionsBuilder<EditorialDbContext>()
            .UseNpgsql(connectionString)
            .AddInterceptors(new UnlockTimesOut())
            .Options;
        await using var context = new EditorialDbContext(options, NoReactions.Dependencies());
        var logger = new FakeLogger<EditorialRepublishLock>();

        var taken = await new EditorialRepublishLock(context, logger).TryTakeAsync(cancellationToken);
        taken.ShouldNotBeNull("no other run may hold the republish's lock while this test takes it");
        Exception? released = null;
        try
        {
            await taken.DisposeAsync();
        }
        catch (TimeoutException exception)
        {
            released = exception;
        }

        await EditorialDatabase.WaitUntilRepublishLockIsFreeAsync(connectionString, cancellationToken);
        released.ShouldBeNull("a failed release is logged, never thrown out of the run's dispose");
        var logged = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        logged.Level.ShouldBe(LogLevel.Warning);
        logged.Exception.ShouldBeOfType<TimeoutException>();
    }

    /// <summary>
    /// A release that fails with a bug rather than a slow or failing database (#380's review), here an
    /// <see cref="InvalidOperationException"/> from the unlock, is logged as an error, so a broken release stands apart from
    /// a slow one; it is still never thrown out of the run's dispose, and closing the session frees the lock.
    /// </summary>
    [Fact]
    public async Task A_run_whose_unlock_hits_a_bug_logs_it_as_an_error_and_leaves_the_lock_free()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var options = new DbContextOptionsBuilder<EditorialDbContext>()
            .UseNpgsql(connectionString)
            .AddInterceptors(new UnlockHitsABug())
            .Options;
        await using var context = new EditorialDbContext(options, NoReactions.Dependencies());
        var logger = new FakeLogger<EditorialRepublishLock>();

        var taken = await new EditorialRepublishLock(context, logger).TryTakeAsync(cancellationToken);
        taken.ShouldNotBeNull("no other run may hold the republish's lock while this test takes it");
        Exception? released = null;
        try
        {
            await taken.DisposeAsync();
        }
        catch (InvalidOperationException exception)
        {
            released = exception;
        }

        await EditorialDatabase.WaitUntilRepublishLockIsFreeAsync(connectionString, cancellationToken);
        released.ShouldBeNull("a failed release is logged, never thrown out of the run's dispose");
        var logged = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        logged.Level.ShouldBe(LogLevel.Error);
        logged.Exception.ShouldBeOfType<InvalidOperationException>();
    }

    private static async Task<RepublishedCounts> RepublishAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostAsync(Republish, null, cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"POST {Republish} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        var counts = await response.Content.ReadFromJsonAsync<RepublishedCounts>(cancellationToken);
        counts.ShouldNotBeNull();
        return counts;
    }

    private static async Task RetireAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        using var retired = await StepAsync(client, id, "retire", cancellationToken);
        retired.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"POST /editorial/course-versions/{id}/retire answered {(int)retired.StatusCode} {await retired.Content.ReadAsStringAsync(cancellationToken)}");
    }

    /// <summary>
    /// Drafts, changes and publishes the next version of a published one, which supersedes it. Its chapter is rewritten,
    /// which sends its question back for approval, so the editor approves it again before publishing.
    /// </summary>
    private static async Task<NextVersion> SupersedeAsync(
        HttpClient client,
        HttpClient publisher,
        Guid id,
        CancellationToken cancellationToken)
    {
        var nextId = await DraftNextAsync(client, id, cancellationToken);
        var drafted = await ContentAsync(client, nextId, cancellationToken);
        var chapter = new Uri(
            $"/editorial/course-versions/{nextId}/chapters/{drafted.Chapters.Single()}",
            UriKind.Relative);
        using (var replaced = await client.PutAsJsonAsync(
            chapter,
            new { title = "Händehygiene", text = "Neu: vor und nach …" },
            cancellationToken))
        {
            replaced.StatusCode.ShouldBe(HttpStatusCode.OK, $"PUT {chapter} answered {(int)replaced.StatusCode}.");
        }

        await SubmitAsync(client, nextId, cancellationToken);
        await ApproveAllAsync(client, nextId, cancellationToken);
        await PublishAsync(publisher, nextId, cancellationToken);
        return await ContentAsync(client, nextId, cancellationToken);
    }

    /// <summary>The ids of the version's chapters and questions, in their order, as the edge answers them.</summary>
    private static async Task<NextVersion> ContentAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        var json = await client.GetStringAsync(
            new Uri($"/editorial/course-versions/{id}", UriKind.Relative),
            cancellationToken);
        using var document = JsonDocument.Parse(json);
        return new NextVersion(
            id,
            [.. document.RootElement.GetProperty("chapters").EnumerateArray().Select(chapter => chapter.GetProperty("id").GetGuid())],
            [.. document.RootElement.GetProperty("questions").EnumerateArray().Select(question => question.GetProperty("id").GetGuid())]);
    }

    /// <summary>Every message on the queue up to the one that completes both versions, whichever of the two comes first.</summary>
    private static Task<IReadOnlyList<JsonElement>> ReceiveBothAsync(
        BrokerChannel channel,
        string queue,
        Guid first,
        Guid second,
        CancellationToken cancellationToken)
    {
        HashSet<Guid> seen = [];
        return Broker.ReceiveUntilAsync<JsonElement>(
            channel,
            queue,
            received =>
            {
                seen.Add(VersionOf(received));
                return seen.Contains(first) && seen.Contains(second);
            },
            cancellationToken);
    }

    /// <summary>
    /// The republished claim-check event carries what the original did under a new identifier, but for its read URL and
    /// its expiry: the same hash, a URL signed by the run (valid until about fifteen minutes after it) that serves bytes
    /// with that hash.
    /// </summary>
    private static async Task ShouldCarryTheSameDocumentUnderAFreshUrlAsync(
        JsonElement original,
        JsonElement republished,
        string release,
        DateTimeOffset republishedAt,
        CancellationToken cancellationToken)
    {
        EventIdentifierOf(republished).ShouldNotBe(EventIdentifierOf(original));
        var originalPayload = WithoutMetadata(original);
        var republishedPayload = WithoutMetadata(republished);
        var originalRelease = originalPayload[release]?.AsObject() ?? throw new InvalidOperationException($"No {release} in {original.GetRawText()}");
        var republishedRelease = republishedPayload[release]?.AsObject() ?? throw new InvalidOperationException($"No {release} in {republished.GetRawText()}");
        var sha256 = republishedRelease["sha256"]?.GetValue<string>();
        sha256.ShouldBe(
            originalRelease["sha256"]?.GetValue<string>(),
            $"a republish of {release} names another document");
        var expiresAt = republishedRelease["expiresAt"]?.GetValue<DateTimeOffset>() ?? throw new InvalidOperationException($"No expiresAt in {republished.GetRawText()}");
        expiresAt.ShouldBeGreaterThan(
            republishedAt.AddMinutes(14),
            $"the republished {release} URL was not signed by the run");
        var readUrl = new Uri(republishedRelease["readUrl"]?.GetValue<string>() ?? throw new InvalidOperationException($"No readUrl in {republished.GetRawText()}"));
        using (var storage = new HttpClient())
        {
            var bytes = await storage.GetByteArrayAsync(readUrl, cancellationToken);
            Convert.ToHexStringLower(SHA256.HashData(bytes)).ShouldBe(
                sha256,
                $"the republished {release} URL serves another document");
        }

        originalPayload.Remove(release);
        republishedPayload.Remove(release);
        JsonNode.DeepEquals(
            originalPayload,
            republishedPayload).ShouldBeTrue($"original:    {originalPayload.ToJsonString()}\nrepublished: {republishedPayload.ToJsonString()}");
    }

    private static void ShouldCarryTheSamePayloadUnderANewIdentifier(
        JsonElement original,
        JsonElement republished)
    {
        EventIdentifierOf(republished).ShouldNotBe(EventIdentifierOf(original));
        var originalPayload = WithoutMetadata(original);
        var republishedPayload = WithoutMetadata(republished);
        JsonNode.DeepEquals(
            originalPayload,
            republishedPayload).ShouldBeTrue($"original:    {originalPayload.ToJsonString()}\nrepublished: {republishedPayload.ToJsonString()}");
    }

    private static JsonObject WithoutMetadata(JsonElement received)
    {
        var payload = JsonNode.Parse(received.GetRawText())?.AsObject() ?? throw new InvalidOperationException($"Not a JSON object: {received.GetRawText()}");
        payload.Remove("metadata").ShouldBeTrue(received.GetRawText());
        return payload;
    }

    private static Guid EventIdentifierOf(JsonElement received) => received.GetProperty("metadata").GetProperty("eventIdentifier").GetGuid();

    private static Guid VersionOf(JsonElement received) => received.GetProperty("courseVersionId").GetGuid();

    /// <summary>The chapter ids of the content document V3's claim check points at, read through its URL.</summary>
    private static async Task<List<Guid>> ChapterIdsOfAsync(
        JsonElement received,
        CancellationToken cancellationToken)
    {
        using var document = await ClaimedDocumentAsync(received, "content", cancellationToken);
        return [.. document.RootElement.GetProperty("chapters").EnumerateArray().Select(chapter => chapter.GetProperty("chapterId").GetGuid())];
    }

    /// <summary>The question ids of the test definition document test definition V2's claim check points at, read through its URL.</summary>
    private static async Task<List<Guid>> QuestionIdsOfAsync(
        JsonElement received,
        CancellationToken cancellationToken)
    {
        using var document = await ClaimedDocumentAsync(received, "questions", cancellationToken);
        return [.. document.RootElement.GetProperty("questions").EnumerateArray().Select(question => question.GetProperty("questionId").GetGuid())];
    }

    private static async Task<JsonDocument> ClaimedDocumentAsync(
        JsonElement received,
        string release,
        CancellationToken cancellationToken)
    {
        var readUrl = new Uri(received.GetProperty(release).GetProperty("readUrl").GetString() ?? throw new InvalidOperationException($"No readUrl in {received.GetRawText()}"));
        using var storage = new HttpClient();
        return JsonDocument.Parse(await storage.GetByteArrayAsync(readUrl, cancellationToken));
    }

    /// <summary>The answer as the test reads it; the module's DTO is not referenced.</summary>
    private sealed record RepublishedCounts(
        int CourseVersions,
        int TestDefinitions,
        int Retirements);

    private sealed record NextVersion(
        Guid Id,
        IReadOnlyList<Guid> Chapters,
        IReadOnlyList<Guid> Questions);

    /// <summary>Fails the unlock's command with a timeout, as a server that does not answer in time would.</summary>
    private sealed class UnlockTimesOut : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("pg_advisory_unlock", StringComparison.Ordinal))
            {
                throw new TimeoutException("The unlock's command timed out.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    /// <summary>Fails the unlock's command with a bug, as a broken release path would.</summary>
    private sealed class UnlockHitsABug : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("pg_advisory_unlock", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The release hit a bug.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
