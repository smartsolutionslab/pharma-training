using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: a republish (ADR 0019) sends <c>CourseVersionPublishedV3</c> (#553: no longer V2) again for every published version and releases
/// each thumbnail again in <c>CourseThumbnailReleasedV1</c>, with a read URL signed when it runs, and counts the
/// releases in its answer. The queues are bound after the version was published, so only the republish can bring them.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialRepublishThumbnailTests(AspireFixture aspire)
{
    private const string CourseVersionPublishedV3Exchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseVersionPublishedV3";
    private const string CourseThumbnailReleasedExchange = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.CourseThumbnailReleasedV1";

    private static readonly Uri Republish = new("/editorial/course-versions/republish", UriKind.Relative);

    [Fact]
    public async Task Queues_bound_after_a_version_with_a_thumbnail_was_published_receive_its_v3_and_its_thumbnail_once_republished()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        var published = await PublishedWithDetailsAsync(
            client,
            publisher,
            "Lagerung von Arzneimitteln.",
            cancellationToken);
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseVersionPublishedV3Exchange, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, CourseThumbnailReleasedExchange, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var announcements = await Broker.BindQueueAsync(channel, CourseVersionPublishedV3Exchange, cancellationToken);
        var releases = await Broker.BindQueueAsync(channel, CourseThumbnailReleasedExchange, cancellationToken);
        var republishedFrom = TimeProvider.System.GetUtcNow();

        var counts = await RepublishAsync(client, cancellationToken);

        counts.ThumbnailReleases.ShouldBeGreaterThanOrEqualTo(1);
        counts.ThumbnailReleases.ShouldBeLessThanOrEqualTo(counts.CourseVersions);
        var announced = await Broker.ReceiveAsync<JsonElement>(
            channel,
            announcements,
            received => VersionOf(received) == published.Id,
            cancellationToken);
        announced.GetProperty("description").GetString().ShouldBe("Lagerung von Arzneimitteln.");
        // The version's own release, from its publish, may still reach the subscription after it is made: the outbox sends it
        // after the publish answers. The republish's is the one whose URL was signed after the republish went out.
        var signedFrom = republishedFrom.AddMinutes(15).AddSeconds(-1);
        var released = await Broker.ReceiveAsync<JsonElement>(
            channel,
            releases,
            received => VersionOf(received) == published.Id && received.GetProperty("expiresAt").GetDateTimeOffset() >= signedFrom,
            cancellationToken);
        released.GetProperty("type").GetString().ShouldBe("Png");
        var readUrl = new Uri(released.GetProperty("readUrl").GetString().ShouldNotBeNull());
        HttpUtility.ParseQueryString(readUrl.Query)["rscd"].ShouldBe("attachment");
        released.GetProperty("expiresAt").GetDateTimeOffset().ShouldBeGreaterThanOrEqualTo(signedFrom);
        using var fetched = await Storage.GetAsync(readUrl, cancellationToken);
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fetched.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(SmallPng);
    }

    private static Guid VersionOf(JsonElement received) => received.GetProperty("courseVersionId").GetGuid();

    private static async Task<RepublishedCounts> RepublishAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostAsync(Republish, null, cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"POST {Republish} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<RepublishedCounts>(cancellationToken)).ShouldNotBeNull();
    }

    private sealed record RepublishedCounts(
        int CourseVersions,
        int TestDefinitions,
        int FileReleases,
        int Retirements,
        int ThumbnailReleases);
}
