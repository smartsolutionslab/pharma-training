using System.Net;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.LearningDatabase;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A report that announces its completion (#277), and a start that announces its session (#679), stores the marker of the
/// event in the same commit (docs/adr/0016). No sweep of this release reads it (#732): it is there for a release before
/// it, beside this one or after a rollback, whose sweep would announce an event without one a second time.
/// </summary>
[Trait("Module", "Learning")]
public class LearningAnnouncementMarkerTests(AspireFixture aspire)
{
    [Fact]
    public async Task A_report_that_completes_the_content_records_its_announcement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("employee-a");
        await MemberAsync(aspire, SubjectOf(client), cancellationToken);
        var published = Published(Guid.CreateVersion7(), ShortVideoSeconds);
        await DeliverAsync(aspire, published, cancellationToken);
        var session = await StartedAsync(client, published, cancellationToken);
        await ReportOkAsync(client, session.Id, ChapterOf(published, "Text"), 100, cancellationToken);
        await ReportOkAsync(client, session.Id, ChapterOf(published, "Pdf"), 100, cancellationToken);
        await Task.Delay(ShortVideoWatched, cancellationToken);

        await ReportOkAsync(client, session.Id, ChapterOf(published, "Video"), 95, cancellationToken);

        var version = await StoredVersionAsync(aspire, session.Id, "content_completed", cancellationToken);
        (await CountAnnouncedAsync(aspire, session.Id, version, cancellationToken)).ShouldBe(
            1,
            "the report's commit did not record the announcement it carried");
    }

    [Fact]
    public async Task A_start_records_its_announcement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("employee-a");
        await MemberAsync(aspire, SubjectOf(client), cancellationToken);
        var published = Published(Guid.CreateVersion7(), ShortVideoSeconds);
        await DeliverAsync(aspire, published, cancellationToken);

        var session = await StartedAsync(client, published, cancellationToken);

        var version = await StoredVersionAsync(aspire, session.Id, "session_started", cancellationToken);
        version.ShouldBe(1);
        (await CountAnnouncedAsync(aspire, session.Id, version, cancellationToken)).ShouldBe(
            1,
            "the start's commit did not record the announcement it carried");
    }

    private static async Task<SessionBody> StartedAsync(
        HttpClient client,
        PublishedEvent published,
        CancellationToken cancellationToken)
    {
        using var started = await StartAsync(client, published.CourseVersionId, cancellationToken);
        started.StatusCode.ShouldBe(HttpStatusCode.Created, await started.Content.ReadAsStringAsync(cancellationToken));
        return await BodyOfAsync(started, cancellationToken);
    }

    private static async Task ReportOkAsync(
        HttpClient client,
        Guid session,
        Guid chapter,
        int percent,
        CancellationToken cancellationToken)
    {
        using var reported = await ReportProgressAsync(client, session, chapter, percent, cancellationToken);
        reported.StatusCode.ShouldBe(HttpStatusCode.OK, await reported.Content.ReadAsStringAsync(cancellationToken));
    }

    private static Guid ChapterOf(
        PublishedEvent published,
        string kind) => published.Chapters.Single(chapter => chapter.Kind == kind).ChapterId;
}
