using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReportProgress;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Memberships;
using static SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions.InMemoryLearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// A learner reports how far they got in one chapter of their own session (story L2): only real progress is stored,
/// a chapter counts once its kind's threshold is reached, and nothing is told about other people's sessions. Only an
/// active member of any pharmacy reports progress (docs/adr/0017, #242); anyone else is refused before a session is
/// loaded. Video progress may not outpace playback (#43, ADR 0024): the film lasts 420 s in Learning's copy, so a test
/// that reports a gain on it lets the film's length pass first.
/// </summary>
public class ReportProgressTests
{
    private static readonly ChapterIdentifier Intro = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Handbook = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Film = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly TimeSpan FilmDuration = TimeSpan.FromSeconds(CourseVersionCopies.VideoSeconds);

    private readonly InMemoryLearningSessions sessions = new();
    private readonly InMemoryMembershipCopies memberships = new();
    private readonly InMemoryCourseVersionCopies copies = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly PersonIdentifier learner = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly CourseIdentifier course = CourseIdentifier.From(Guid.CreateVersion7());
    private readonly CourseVersionIdentifier version = CourseVersionIdentifier.From(Guid.CreateVersion7());
    private readonly MemberCopy membership;
    private readonly InMemoryAnnouncedEvents announced;

    public ReportProgressTests()
    {
        announced = new InMemoryAnnouncedEvents(sessions);
        membership = MembershipCopyRows.Started(learner);
        memberships.Hold(membership);
        copies.Hold(CopyOf(version, CourseVersionCopies.VideoSeconds));
    }

    [Fact]
    public async Task Progress_on_ones_own_session_is_stored()
    {
        var session = await StartedAsync();
        var saves = sessions.Saves;
        time.Advance(TimeSpan.FromMinutes(5));

        var reported = await ReportAsync(session, Film, 60);

        (reported is Unit).ShouldBeTrue();
        sessions.Saves.ShouldBe(saves + 1);
        var recorded = sessions.Streams[session.Value].OfType<ChapterProgressRecorded>().ShouldHaveSingleItem();
        recorded.Chapter.ShouldBe(Film);
        recorded.Progress.ShouldBe(ProgressPercent.From(60));
        recorded.RecordedAt.ShouldBe(Timestamp.From(time.GetUtcNow()));
    }

    [Fact]
    public async Task An_older_or_repeated_report_stores_nothing()
    {
        var session = await StartedAsync();
        time.Advance(FilmDuration);
        ((await ReportAsync(session, Film, 60)) is Unit).ShouldBeTrue();
        var stored = sessions.Streams[session.Value].Count;
        var saves = sessions.Saves;

        var older = await ReportAsync(session, Film, 40);
        var repeated = await ReportAsync(session, Film, 60);

        (older is Unit).ShouldBeTrue();
        (repeated is Unit).ShouldBeTrue();
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        sessions.Saves.ShouldBe(saves);
    }

    [Fact]
    public async Task A_video_chapter_completes_at_95_percent_and_a_text_chapter_at_100()
    {
        var session = await StartedAsync();

        time.Advance(FilmDuration);
        await ReportAsync(session, Film, 94);
        CompletedChapters(session).ShouldBeEmpty();
        time.Advance(FilmDuration);
        await ReportAsync(session, Film, 95);
        CompletedChapters(session).ShouldBe([Film]);

        await ReportAsync(session, Intro, 99);
        CompletedChapters(session).ShouldBe([Film]);
        await ReportAsync(session, Intro, 100);
        CompletedChapters(session).ShouldBe([Film, Intro]);

        await ReportAsync(session, Handbook, 99);
        CompletedChapters(session).ShouldBe([Film, Intro]);
        await ReportAsync(session, Handbook, 100);
        CompletedChapters(session).ShouldBe([Film, Intro, Handbook]);
    }

    [Fact]
    public async Task Another_persons_session_is_not_found_for_an_active_member()
    {
        var session = await StartedAsync();
        var stored = sessions.Streams[session.Value].Count;
        var saves = sessions.Saves;

        var reported = await ReportAsync(session, ActiveMember(), Film, 60);

        (reported is ApiError).ShouldBeTrue();
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-not-found");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.NotFound);
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        sessions.Saves.ShouldBe(saves);
    }

    [Fact]
    public async Task An_unknown_session_is_not_found()
    {
        var unknown = LearningSessionIdentifier.New();

        var reported = await ReportAsync(unknown, Film, 60);

        (reported is ApiError).ShouldBeTrue();
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-not-found");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.NotFound);
        sessions.Streams.ShouldBeEmpty();
        sessions.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task A_chapter_outside_the_session_is_refused_with_422()
    {
        var session = await StartedAsync();
        var saves = sessions.Saves;

        var reported = await ReportAsync(session, ChapterIdentifier.From(Guid.CreateVersion7()), 100);

        (reported is ApiError).ShouldBeTrue();
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.chapter-not-in-course");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        sessions.Saves.ShouldBe(saves);
    }

    [Fact]
    public async Task A_finished_session_refuses_progress_with_409()
    {
        var session = await StartedAsync();
        await ChangeAsync(session, started => started.Finish(Now()));
        var stored = sessions.Streams[session.Value].Count;
        var saves = sessions.Saves;

        var reported = await ReportAsync(session, Film, 60);

        (reported is ApiError).ShouldBeTrue();
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-finished");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.Conflict);
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        sessions.Saves.ShouldBe(saves);
    }

    [Fact]
    public async Task Completing_the_last_chapter_publishes_ContentCompletedV1_once_with_its_ids()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Published.ShouldBeEmpty();
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 95);

        (reported is Unit).ShouldBeTrue();
        var completed = sessions.Published.ShouldHaveSingleItem().ShouldBeOfType<ContentCompletedV1>();
        completed.SessionId.ShouldBe(session.Value);
        completed.PersonId.ShouldBe(learner.Value);
        completed.CourseId.ShouldBe(course.Value);
        completed.CourseVersionId.ShouldBe(version.Value);
        sessions.Commits.ShouldBe(1);
        sessions.Streams[session.Value].OfType<ContentCompleted>().ShouldHaveSingleItem();

        // One commit stores the session, its announcement and the marker that it was announced.
        sessions.Steps.ShouldBe([Saved, Saved, Saved, Queued, InMemoryAnnouncedEvents.Marked, Committed]);
    }

    /// <summary>
    /// The marker of the announced completion (#277) is added before the one commit that also carries its
    /// ContentCompletedV1, so the two are stored together or not at all. It names the session's stream and the version
    /// Marten stores the ContentCompleted at: the session's version before the save plus its place among the pending events.
    /// </summary>
    [Fact]
    public async Task The_report_that_completes_the_content_records_its_announcement_in_the_same_commit()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Steps.Clear();
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 95);

        (reported is Unit).ShouldBeTrue();
        var marker = announced.Added.ShouldHaveSingleItem();
        marker.StreamId.ShouldBe(session);
        marker.StreamVersion.Value.ShouldBe(StoredVersionOfContentCompleted(session));
        marker.AnnouncedAt.Value.ShouldBe(time.GetUtcNow());
        sessions.Published.ShouldHaveSingleItem().ShouldBeOfType<ContentCompletedV1>();
        sessions.Commits.ShouldBe(1);
        sessions.Steps.ShouldBe([Saved, Queued, InMemoryAnnouncedEvents.Marked, Committed]);
    }

    [Fact]
    public async Task A_report_that_does_not_complete_the_content_records_no_announcement()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 95);

        (reported is Unit).ShouldBeTrue();
        CompletedChapters(session).ShouldBe([Intro, Film]);
        announced.Added.ShouldBeEmpty();
        sessions.Steps.ShouldNotContain(InMemoryAnnouncedEvents.Marked);
    }

    [Fact]
    public async Task A_report_that_lost_the_race_records_no_announcement()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Steps.Clear();
        time.Advance(FilmDuration);
        sessions.LoseNextCommit();

        var reported = await ReportAsync(session, Film, 95);

        (reported is ApiError).ShouldBeTrue("the lost append was answered as a success");
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-changed");
        announced.Committed.ShouldBeEmpty();
        sessions.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_after_content_completed_publishes_nothing()
    {
        var session = await CompletedAsync();
        var saves = sessions.Saves;
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 100);

        (reported is Unit).ShouldBeTrue();
        sessions.Saves.ShouldBe(saves + 1);
        sessions.Published.Count.ShouldBe(1);
        sessions.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_report_that_completes_nothing_publishes_nothing_and_commits_nothing()
    {
        var session = await StartedAsync();
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 60);

        (reported is Unit).ShouldBeTrue();
        sessions.Published.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBe([Saved]);
    }

    [Fact]
    public async Task After_chapters_reopen_completing_them_publishes_ContentCompletedV1_again()
    {
        var session = await CompletedAsync();
        await ChangeAsync(
            session,
            completed => completed.ReopenChapters(ExhaustionNotice.From(Guid.CreateVersion7()), [Intro], Now()));

        await ReportAsync(session, Intro, 99);
        sessions.Published.Count.ShouldBe(1);
        var reported = await ReportAsync(session, Intro, 100);

        (reported is Unit).ShouldBeTrue();
        sessions.Published.Count.ShouldBe(2);
        sessions.Published.OfType<ContentCompletedV1>().Select(completed => completed.SessionId).ShouldBe([session.Value, session.Value]);
        sessions.Commits.ShouldBe(2);
        sessions.Streams[session.Value].OfType<ContentCompleted>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task A_refused_report_publishes_nothing()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Steps.Clear();

        var outside = await ReportAsync(session, ChapterIdentifier.From(Guid.CreateVersion7()), 100);
        var someoneElse = await ReportAsync(session, ActiveMember(), Film, 100);
        var unknown = await ReportAsync(LearningSessionIdentifier.New(), Film, 100);

        (outside is ApiError).ShouldBeTrue();
        (someoneElse is ApiError).ShouldBeTrue();
        (unknown is ApiError).ShouldBeTrue();
        sessions.Published.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_whose_save_deadlocked_answers_409_concurrent_save_and_records_nothing()
    {
        var session = await StartedAsync();
        var stored = sessions.Streams[session.Value].Count;
        time.Advance(FilmDuration);
        sessions.LoseNextCommit(LostRaces.Deadlocked("40P01"));

        var reported = await ReportAsync(session, Film, 60);

        (reported is ApiError).ShouldBeTrue("the deadlocked append was answered as a success");
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.concurrent-save");
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        announced.Added.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_that_loses_the_race_answers_409_session_changed()
    {
        var session = await StartedAsync();
        var stored = sessions.Streams[session.Value].Count;
        time.Advance(FilmDuration);
        sessions.LoseNextCommit();

        var reported = await ReportAsync(session, Film, 60);

        (reported is ApiError).ShouldBeTrue("the lost append was answered as a success");
        reported.Value.ShouldBeAssignableTo<ApiError>().ShouldBe(LearningSessionFailures.Changed(session));
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-changed");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.Conflict);
        sessions.Streams[session.Value].Count.ShouldBe(stored);
    }

    [Fact]
    public async Task A_report_that_loses_the_race_publishes_nothing()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Steps.Clear();
        time.Advance(FilmDuration);
        sessions.LoseNextCommit();

        var reported = await ReportAsync(session, Film, 95);

        (reported is ApiError).ShouldBeTrue("the lost append was answered as a success");
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.session-changed");
        sessions.Published.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBeEmpty();
        sessions.Streams[session.Value].OfType<ContentCompleted>().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_person_whose_membership_ended_may_not_report_progress_on_their_own_session()
    {
        var session = await StartedAsync();
        var stored = sessions.Streams[session.Value].Count;
        var saves = sessions.Saves;
        memberships.Hold(MembershipCopyRows.EndingOf(membership));

        var reported = await ReportAsync(session, Film, 60);

        ShouldBeRefusedAsNonMember(reported);
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        sessions.Saves.ShouldBe(saves);
        sessions.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_person_whose_membership_ended_completing_the_content_publishes_nothing()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        sessions.Steps.Clear();
        memberships.Hold(MembershipCopyRows.EndingOf(membership));

        var reported = await ReportAsync(session, Film, 95);

        ShouldBeRefusedAsNonMember(reported);
        sessions.Published.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBeEmpty();
        sessions.Streams[session.Value].OfType<ContentCompleted>().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_membership_is_checked_before_the_session_is_loaded()
    {
        var session = await StartedAsync();
        memberships.Hold(MembershipCopyRows.EndingOf(membership));
        var loads = sessions.Loads;

        var reported = await ReportAsync(session, Film, 60);

        ShouldBeRefusedAsNonMember(reported);
        sessions.Loads.ShouldBe(loads, "the session was loaded for a person who is no active member");
    }

    [Fact]
    public async Task A_person_without_a_membership_is_refused_alike_for_an_unknown_and_another_persons_session()
    {
        var session = await StartedAsync();
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());

        var another = await ReportAsync(session, stranger, Film, 60);
        var unknown = await ReportAsync(LearningSessionIdentifier.New(), stranger, Film, 60);

        ShouldBeRefusedAsNonMember(another);
        ShouldBeRefusedAsNonMember(unknown);
        another.Value.ShouldBeAssignableTo<ApiError>().ShouldBe(unknown.Value.ShouldBeAssignableTo<ApiError>());
        sessions.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_member_of_another_pharmacy_reports_progress_although_an_earlier_membership_ended()
    {
        var session = await StartedAsync();
        memberships.Hold(MembershipCopyRows.EndingOf(membership));
        memberships.Hold(MembershipCopyRows.Started(learner));
        time.Advance(FilmDuration);

        var reported = await ReportAsync(session, Film, 60);

        (reported is Unit).ShouldBeTrue();
        sessions.Streams[session.Value].OfType<ChapterProgressRecorded>().ShouldHaveSingleItem();
    }

    /// <summary>
    /// The player reports the end of the last chapter and the tab closes before the commit: the session and its
    /// announcement are one commit, so neither is stored, and the next report completes and announces the content.
    /// </summary>
    [Fact]
    public async Task Completing_the_content_for_a_caller_that_goes_away_before_the_commit_stores_nothing_and_the_next_report_announces_it()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        time.Advance(FilmDuration);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        sessions.CancelBeforeNextCommit(caller);

        await Should.ThrowAsync<OperationCanceledException>(() => Handler().HandleAsync(
            new ReportProgress(session, learner, Film, ProgressPercent.From(95)),
            caller.Token));

        sessions.Streams[session.Value].OfType<ContentCompleted>().ShouldBeEmpty();
        sessions.Published.ShouldBeEmpty();

        ((await ReportAsync(session, Film, 95)) is Unit).ShouldBeTrue();

        sessions.Published.ShouldHaveSingleItem().ShouldBeOfType<ContentCompletedV1>().SessionId.ShouldBe(session.Value);
        sessions.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_video_jump_to_95_percent_seconds_after_the_start_is_refused_with_422_and_stores_nothing()
    {
        var session = await StartedAsync();
        var stored = sessions.Streams[session.Value].Count;
        var saves = sessions.Saves;
        time.Advance(TimeSpan.FromSeconds(5));

        var reported = await ReportAsync(session, Film, 95);

        (reported is ApiError).ShouldBeTrue("a jump to 95 % five seconds after the start was accepted");
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.progress-too-fast");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        sessions.Streams[session.Value].Count.ShouldBe(stored);
        sessions.Saves.ShouldBe(saves);
        sessions.Published.ShouldBeEmpty();
        sessions.Commits.ShouldBe(0);
        sessions.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_video_reported_after_its_playback_time_is_recorded()
    {
        var session = await StartedAsync();
        time.Advance(TimeSpan.FromSeconds(320));

        var reported = await ReportAsync(session, Film, 95);

        (reported is Unit).ShouldBeTrue();
        CompletedChapters(session).ShouldBe([Film]);
    }

    [Fact]
    public async Task The_duration_comes_from_the_copy_of_the_sessions_course_version()
    {
        // The other version, held from the constructor, has the same film at 420 s; the session's lasts 60 s.
        var shortVersion = CourseVersionIdentifier.From(Guid.CreateVersion7());
        copies.Hold(CopyOf(shortVersion, 60));
        var session = await StartedAsync(shortVersion);

        // 95 points of 60 s need 45.6 s.
        time.Advance(TimeSpan.FromSeconds(45));
        var early = await ReportAsync(session, Film, 95);
        time.Advance(TimeSpan.FromSeconds(1));
        var reported = await ReportAsync(session, Film, 95);

        (early is ApiError).ShouldBeTrue("95 % of a 60 s film after 45 s was accepted");
        early.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.progress-too-fast");
        (reported is Unit).ShouldBeTrue("95 % of a 60 s film after 46 s was refused");
        CompletedChapters(session).ShouldBe([Film]);
    }

    [Fact]
    public async Task A_refused_report_is_accepted_once_enough_time_has_passed()
    {
        var session = await StartedAsync();
        time.Advance(TimeSpan.FromSeconds(5));
        var refused = await ReportAsync(session, Film, 95);
        time.Advance(TimeSpan.FromSeconds(315));

        var reported = await ReportAsync(session, Film, 95);

        (refused is ApiError).ShouldBeTrue("a jump to 95 % five seconds after the start was accepted");
        refused.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.progress-too-fast");
        (reported is Unit).ShouldBeTrue();
        CompletedChapters(session).ShouldBe([Film]);
    }

    [Fact]
    public async Task Text_reported_complete_at_once_is_recorded()
    {
        var session = await StartedAsync();

        var reported = await ReportAsync(session, Intro, 100);

        (reported is Unit).ShouldBeTrue();
        CompletedChapters(session).ShouldBe([Intro]);
    }

    [Fact]
    public async Task A_video_chapter_the_copy_holds_no_duration_for_is_a_bug()
    {
        var broken = CourseVersionIdentifier.From(Guid.CreateVersion7());
        copies.Hold(CopyOf(broken, null));
        var session = await StartedAsync(broken);
        time.Advance(FilmDuration);

        await Should.ThrowAsync<InvalidOperationException>(() => ReportAsync(session, Film, 95));
    }

    private static void ShouldBeRefusedAsNonMember(Result<Unit> reported)
    {
        (reported is ApiError).ShouldBeTrue("the handler let a person who is no active member report progress");
        reported.Value.ShouldBeAssignableTo<ApiError>().Code.ShouldBe("learning.membership-missing");
        reported.Value.ShouldBeAssignableTo<ApiError>().Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>Another person, an active member of a pharmacy of their own.</summary>
    private PersonIdentifier ActiveMember()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        memberships.Hold(MembershipCopyRows.Started(person));
        return person;
    }

    private static CourseVersionCopy CopyOf(
        CourseVersionIdentifier courseVersion,
        int? videoSeconds) =>
        CourseVersionCopies.Of(
            courseVersion.Value,
            videoSeconds,
            (Intro.Value, 1, ChapterKind.Text),
            (Handbook.Value, 2, ChapterKind.Pdf),
            (Film.Value, 3, ChapterKind.Video));

    private ReportProgressHandler Handler() => new(
        memberships,
        sessions,
        sessions,
        announced,
        copies,
        time,
        NullLogger<ReportProgressHandler>.Instance);

    /// <summary>A session whose every chapter the learner completed through the use case, so its first ContentCompletedV1 is published.</summary>
    private async Task<LearningSessionIdentifier> CompletedAsync()
    {
        var session = await StartedAsync();
        await ReportAsync(session, Intro, 100);
        await ReportAsync(session, Handbook, 100);
        time.Advance(FilmDuration);
        await ReportAsync(session, Film, 95);
        sessions.Published.ShouldHaveSingleItem();
        return session;
    }

    private Task<Result<Unit>> ReportAsync(
        LearningSessionIdentifier session,
        ChapterIdentifier chapter,
        int percent) =>
        ReportAsync(session, learner, chapter, percent);

    private Task<Result<Unit>> ReportAsync(
        LearningSessionIdentifier session,
        PersonIdentifier by,
        ChapterIdentifier chapter,
        int percent) =>
        Handler().HandleAsync(
            new ReportProgress(session, by, chapter, ProgressPercent.From(percent)),
            TestContext.Current.CancellationToken);

    /// <summary>The learner's first run of the version, with one chapter of each kind, stored as starting it stores it; the steps start counting after it.</summary>
    private Task<LearningSessionIdentifier> StartedAsync() => StartedAsync(version);

    private async Task<LearningSessionIdentifier> StartedAsync(CourseVersionIdentifier courseVersion)
    {
        var id = LearningSessionIdentifier.For(learner, courseVersion, SessionRun.First);
        var session = LearningSession.Start(id, learner, course, courseVersion, [Intro], [Handbook], [Film], Now());
        await sessions.StoreAsync(session);
        sessions.Steps.Clear();
        return id;
    }

    /// <summary>Stores what another use case would have done to the session (finishing it, reopening chapters), without announcing anything.</summary>
    private async Task ChangeAsync(
        LearningSessionIdentifier id,
        Action<LearningSession> change)
    {
        var session = (await sessions.LoadAsync<LearningSession>(
            id,
            TestContext.Current.CancellationToken)).ShouldNotBeNull();
        change(session);
        await sessions.StoreAsync(session);
        sessions.Steps.Clear();
    }

    /// <summary>The version Marten gives the stream's only ContentCompleted: its place in the stream, counted from 1.</summary>
    private long StoredVersionOfContentCompleted(LearningSessionIdentifier session) =>
        sessions.Streams[session.Value].FindIndex(stored => stored is ContentCompleted) + 1;

    private List<ChapterIdentifier> CompletedChapters(LearningSessionIdentifier session) =>
        [.. sessions.Streams[session.Value].OfType<ChapterCompleted>().Select(completed => completed.Chapter)];

    private Timestamp Now() => Timestamp.From(time.GetUtcNow());
}
