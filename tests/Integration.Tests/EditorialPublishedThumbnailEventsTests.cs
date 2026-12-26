using System.Net;
using System.Text.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: publishing a version with a description and a thumbnail puts <c>CourseVersionPublishedV3</c> (#553: no longer V2), with the
/// description, and <c>CourseThumbnailReleasedV1</c>, with a read URL Editorial signed on its own container for fifteen
/// minutes as an image attachment, on the broker. A version of the test's own is published first, so Wolverine has
/// declared both exchanges, which no queue was bound to before.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialPublishedThumbnailEventsTests(AspireFixture aspire)
{
    private const string CourseVersionPublishedV3Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV3";
    private const string CourseThumbnailReleasedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseThumbnailReleasedV1";

    [Fact]
    public async Task Publishing_a_version_with_a_description_and_a_thumbnail_puts_v3_and_the_thumbnail_release_on_the_broker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await PublishedWithDetailsAsync(client, publisher, "Zum Aufwärmen.", cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseThumbnailReleasedExchange, cancellationToken);
        var announcements = await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken);
        var releases = await Broker.BindQueueAsync(channel, CourseThumbnailReleasedExchange, cancellationToken);

        var signedAfter = TimeProvider.System.GetUtcNow();
        var published = await PublishedWithDetailsAsync(
            client,
            publisher,
            "Hygiene in der Apotheke:\nHände, Flächen, Geräte.",
            cancellationToken);

        var announced = await Broker.ReceiveAsync<JsonElement>(
            channel,
            announcements,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        announced.GetProperty("courseId").GetGuid().ShouldBe(published.CourseId);
        announced.GetProperty("versionNumber").GetInt32().ShouldBe(1);
        announced.GetProperty("description").GetString().ShouldBe("Hygiene in der Apotheke:\nHände, Flächen, Geräte.");
        announced.GetProperty("content").GetProperty("sha256").GetString().ShouldNotBeNullOrWhiteSpace();

        var released = await Broker.ReceiveAsync<JsonElement>(
            channel,
            releases,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        released.GetProperty("type").GetString().ShouldBe("Png");
        var readUrl = new Uri(released.GetProperty("readUrl").GetString().ShouldNotBeNull());
        readUrl.AbsolutePath.ShouldContain("/editorial/course-versions/");
        var query = HttpUtility.ParseQueryString(readUrl.Query);
        query["sp"].ShouldBe("r");
        query["rsct"].ShouldBe("image/png");
        query["rscd"].ShouldBe("attachment");
        var expiresAt = released.GetProperty("expiresAt").GetDateTimeOffset();
        expiresAt.ShouldBeGreaterThan(signedAfter);
        expiresAt.ShouldBeLessThanOrEqualTo(TimeProvider.System.GetUtcNow().AddMinutes(15));
        using var fetched = await Storage.GetAsync(readUrl, cancellationToken);
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fetched.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(SmallPng);
    }

    private static Guid VersionOf(JsonElement received) => received.GetProperty("courseVersionId").GetGuid();
}
