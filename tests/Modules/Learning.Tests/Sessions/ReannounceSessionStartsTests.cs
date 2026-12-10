using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceSessionStarts;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.StartLearningSession;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Memberships;
using static SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions.InMemoryLearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// One pass of Learning's announcement sweep of session starts (#679, docs/adr/0016). A start stores the new session's
/// stream before it commits the announcement with its marker; when that commit fails, the session stays stored and
/// unannounced, and a resume announces nothing. Every stored SessionStarted without a committed marker is announced as
/// the start would have announced it (LearningSessionStartedV1, the same mapping), oldest first, each with its marker in
/// a commit of its own, and never again once its marker is committed. A pass asks only for the starts stored between the
/// lookback and the grace period ago, at most a batch of them.
/// </summary>
public class ReannounceSessionStartsTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Intro = Guid.CreateVersion7();

    private readonly FakeTimeProvider time = new(Now);
    private readonly InMemoryLearningSessions sessions = new();
    private readonly InMemoryCourseVersionCopies copies = new();
    private readonly InMemoryMembershipCopies memberships = new();
    private readonly FakeLogger<ReannounceSessionStartsHandler> logger = new();
    private readonly InMemoryAnnouncedEvents announced;
    private readonly InMemoryUnannouncedSessionStarts unannounced;
    private readonly CourseVersionCopy version;

    public ReannounceSessionStartsTests()
    {
        announced = new InMemoryAnnouncedEvents(sessions);
        unannounced = new InMemoryUnannouncedSessionStarts(sessions, announced);
        version = CourseVersionCopies.Of(Guid.CreateVersion7(), (Intro, 1, ChapterKind.Text));
        copies.Hold(version);
    }

    private CourseVersionId Version => CourseVersionId.From(version.Id);

    /// <summary>
    /// The issue's case: the outbox commit fails after the append, so the request fails while the session stays stored,
    /// and nothing announces it: a resume announces nothing. The next pass announces it, and only it: the start whose
    /// commit happened carries its marker. A second pass announces nothing more.
    /// </summary>
    [Fact]
    public async Task A_start_whose_outbox_commit_fails_after_the_append_is_announced_by_the_next_pass_and_only_it()
    {
        var announcedLearner = Member();
        var lostLearner = Member();
        var delivered = await StartAsync(announcedLearner);
        sessions.FailNextCommit();

        await Should.ThrowAsync<DatabaseUnavailable>(() => StartAsync(lostLearner));

        var lost = LearningSessionId.For(lostLearner, Version, SessionRun.First).Value;
        var stored = sessions.Streams[lost].ShouldHaveSingleItem().ShouldBeOfType<SessionStarted>();
        sessions.Published.ShouldHaveSingleItem().ShouldBeOfType<LearningSessionStartedV1>().SessionId.ShouldBe(delivered.Value.Id);
        announced.Committed.ShouldNotContain(
            marker => marker.StreamId == lost,
            "the commit that failed kept the marker of the announcement it rolled back");
        time.Advance(TimeSpan.FromMinutes(3));
        var now = time.GetUtcNow();
        var commits = sessions.Commits;

        var passed = await PassAsync(Settings());

        passed.IsSuccess.ShouldBeTrue();
        sessions.Published.Count.ShouldBe(
            2,
            "the pass did not announce exactly the one start whose announcement never left");
        sessions.Published[^1].ShouldBe(stored.ToIntegrationEvent());
        announced.Committed.Select(marker => (marker.StreamId, marker.StreamVersion, marker.AnnouncedAt))
            .ShouldBe([(delivered.Value.Id, 1L, Now), (lost, 1L, now)]);
        sessions.Commits.ShouldBe(commits + 1);

        await PassAsync(Settings());

        sessions.Published.Count.ShouldBe(2, "a second pass announced a start whose marker is committed");
        sessions.Commits.ShouldBe(commits + 1);
    }

    [Fact]
    public async Task A_pass_announces_each_unannounced_start_with_its_marker_one_commit_each()
    {
        var older = await StoredAsync();
        time.Advance(TimeSpan.FromMinutes(10));
        var newer = await StoredAsync();
        time.Advance(TimeSpan.FromMinutes(3));
        var now = time.GetUtcNow();

        var passed = await PassAsync(Settings());

        passed.IsSuccess.ShouldBeTrue();

        // The in-memory unit of work leaves the metadata to the real one, so the payloads compare as the mapping builds them.
        sessions.Published.ShouldBe([older.ToIntegrationEvent(), newer.ToIntegrationEvent()]);
        announced.Committed.Select(marker => (marker.StreamId, marker.StreamVersion, marker.AnnouncedAt))
            .ShouldBe([(older.Session.Value, 1L, now), (newer.Session.Value, 1L, now)]);
        sessions.Commits.ShouldBe(2);
        sessions.Steps.ShouldBe(
        [
            Saved, Saved,
            Queued, InMemoryAnnouncedEvents.Marked, Committed,
            Queued, InMemoryAnnouncedEvents.Marked, Committed,
        ]);
    }

    [Fact]
    public async Task A_pass_asks_for_the_window_between_lookback_and_grace_period_and_the_batch_size()
    {
        time.Advance(TimeSpan.FromMinutes(42));
        var now = time.GetUtcNow();

        await PassAsync(Settings(gracePeriod: "00:00:30", lookback: "2.00:00:00", batchSize: "7"));

        var asked = unannounced.Asked.ShouldHaveSingleItem();
        asked.StoredFrom.ShouldBe(now - TimeSpan.FromDays(2));
        asked.StoredUntil.ShouldBe(now - TimeSpan.FromSeconds(30));
        asked.Limit.ShouldBe(7);
    }

    [Fact]
    public async Task A_pass_logs_a_warning_per_start_it_announces_again_naming_its_stream_and_not_the_learner()
    {
        var lost = await StoredAsync();
        time.Advance(TimeSpan.FromMinutes(3));

        await PassAsync(Settings());

        var warning = logger.Collector.GetSnapshot().Where(record => record.Level >= LogLevel.Warning).ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain(
            $"Re-announced SessionStarted of stream {lost.Session.Value} at version 1,",
            Case.Insensitive);
        warning.GetStructuredStateValue("EventType").ShouldBe(nameof(SessionStarted));
        warning.GetStructuredStateValue("StreamId").ShouldBe(lost.Session.Value.ToString());
        warning.GetStructuredStateValue("StreamVersion").ShouldBe("1");
        warning.Message.ShouldNotContain(lost.Learner.Value.ToString(), Case.Insensitive);
    }

    [Fact]
    public async Task A_start_that_cannot_be_read_is_skipped_with_one_warning_and_the_others_are_announced()
    {
        var unreadable = await StoredAsync();
        var readable = await StoredAsync();
        unannounced.Unreadable.Add(unreadable.Session.Value);

        var passed = await PassAsync(Settings());

        passed.IsSuccess.ShouldBeTrue();
        sessions.Published.ShouldBe([readable.ToIntegrationEvent()]);
        announced.Committed.ShouldHaveSingleItem().StreamId.ShouldBe(readable.Session.Value);
        var skipped = logger.Collector.GetSnapshot()
            .Where(record => record.Level == LogLevel.Warning && record.GetStructuredStateValue("Count") != null)
            .ShouldHaveSingleItem();
        skipped.GetStructuredStateValue("Count").ShouldBe("1");
        skipped.GetStructuredStateValue("EventType").ShouldBe(nameof(SessionStarted));
        skipped.GetStructuredStateValue("FirstStreamId").ShouldBe(unreadable.Session.Value.ToString());
        skipped.GetStructuredStateValue("FirstStreamVersion").ShouldBe("1");
        skipped.GetStructuredStateValue("FirstFailureType").ShouldBe(nameof(JsonException));
        skipped.Message.ShouldNotContain(unreadable.Learner.Value.ToString(), Case.Insensitive);
        skipped.Exception.ShouldBeNull();
    }

    [Fact]
    public async Task A_database_that_fails_while_a_start_is_loaded_ends_the_pass_with_the_failure()
    {
        // An outage is not unreadable data: it ends the pass, which the periodic service logs as an error, and nothing
        // after it is announced.
        var unreachable = await StoredAsync();
        await StoredAsync();
        unannounced.Unreachable.Add(unreachable.Session.Value);

        await Should.ThrowAsync<DatabaseUnavailable>(() => PassAsync(Settings()));

        sessions.Published.ShouldBeEmpty();
        announced.Committed.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_pass_with_nothing_unannounced_commits_nothing()
    {
        var passed = await PassAsync(Settings());

        passed.IsSuccess.ShouldBeTrue();
        unannounced.Asked.ShouldHaveSingleItem();
        sessions.Published.ShouldBeEmpty();
        announced.Added.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBeEmpty();
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Warning);
    }

    private static AnnouncementSweepSettings Settings(
        string? gracePeriod = null,
        string? lookback = null,
        string? batchSize = null) =>
        AnnouncementSweepSettings.From(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                [
                    new KeyValuePair<string, string?>("Learning:AnnouncementSweep:GracePeriod", gracePeriod),
                    new KeyValuePair<string, string?>("Learning:AnnouncementSweep:Lookback", lookback),
                    new KeyValuePair<string, string?>("Learning:AnnouncementSweep:BatchSize", batchSize),
                ])
                .Build(),
            "Learning");

    /// <summary>An active member of any pharmacy, who may start a session.</summary>
    private PersonId Member()
    {
        var person = PersonId.From(Guid.CreateVersion7());
        memberships.Hold(MembershipCopyRows.Started(person));
        return person;
    }

    /// <summary>A new learner's session stored now, as a start whose commit never happened leaves it: its stream, no announcement, no marker.</summary>
    private async Task<SessionStarted> StoredAsync()
    {
        var learner = PersonId.From(Guid.CreateVersion7());
        var session = LearningSession.Start(
            LearningSessionId.For(learner, Version, SessionRun.First),
            learner,
            CourseId.From(version.CourseId),
            Version,
            [ChapterId.From(Intro)],
            [],
            [],
            Timestamp.From(time.GetUtcNow()));
        await sessions.SaveAsync(session, TestContext.Current.CancellationToken);
        return sessions.Streams[session.Id.Value].ShouldHaveSingleItem().ShouldBeOfType<SessionStarted>();
    }

    private Task<Result<LearningSessionStart, ApiError>> StartAsync(PersonId learner) =>
        new StartLearningSessionHandler(copies, memberships, sessions, sessions, sessions, announced, time)
            .HandleAsync(new StartLearningSession(learner, Version), TestContext.Current.CancellationToken);

    private Task<Result<Unit, ApiError>> PassAsync(AnnouncementSweepSettings settings) =>
        new ReannounceSessionStartsHandler(unannounced, announced, sessions, settings, time, logger)
            .HandleAsync(new ReannounceSessionStarts(), TestContext.Current.CancellationToken);
}
