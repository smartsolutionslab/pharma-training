using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.LearningSessions;

public class LearningSessionViewProjectionTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    // The film's whole length after the start, and again after that: any gain on it is watched at a plausible pace by then (ADR 0024).
    private static readonly Timestamp Later = Timestamp.From(Now.Value.AddSeconds(420));
    private static readonly Timestamp Rewatched = Timestamp.From(Later.Value.AddSeconds(420));
    private static readonly VideoDuration? FilmDuration = VideoDuration.From(420);
    private static readonly ChapterIdentifier Intro = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Handbook = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Film = ChapterIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public void A_started_session_is_viewed_in_progress_with_every_chapter_at_0()
    {
        var id = LearningSessionIdentifier.New();
        var learner = PersonIdentifier.From(Guid.CreateVersion7());
        var course = CourseIdentifier.From(Guid.CreateVersion7());
        var version = CourseVersionIdentifier.From(Guid.CreateVersion7());
        var session = LearningSession.Start(id, learner, course, version, [Intro], [Handbook], [Film], Now);

        var view = LearningSessionViews.Project(Pending(session));

        view.Id.ShouldBe(id.Value);
        view.LearnerId.ShouldBe(learner.Value);
        view.CourseId.ShouldBe(course.Value);
        view.CourseVersionId.ShouldBe(version.Value);
        view.Status.ShouldBe(SessionStatus.InProgress);
        view.StartedAt.ShouldBe(Now.Value);
        view.Chapters
            .Select(chapter => (chapter.ChapterId, chapter.Kind, chapter.ProgressPercent, chapter.Completed))
            .ShouldBe(
            [
                (Intro.Value, ChapterKind.Text, 0, false),
                (Handbook.Value, ChapterKind.Pdf, 0, false),
                (Film.Value, ChapterKind.Video, 0, false),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void The_modules_reads_answer_the_view_as_its_own_values()
    {
        var id = LearningSessionIdentifier.New();
        var learner = PersonIdentifier.From(Guid.CreateVersion7());
        var course = CourseIdentifier.From(Guid.CreateVersion7());
        var version = CourseVersionIdentifier.From(Guid.CreateVersion7());
        var session = LearningSession.Start(id, learner, course, version, [Intro], [Handbook], [Film], Now);
        session.RecordProgress(Intro, ProgressPercent.Complete, null, Later);
        session.RecordProgress(Handbook, ProgressPercent.From(40), null, Later);

        var viewed = LearningSessionViews.Viewed(Pending(session));

        (viewed.Id, viewed.Learner, viewed.Course, viewed.CourseVersion).ShouldBe((id, learner, course, version));
        viewed.Status.ShouldBe(SessionStatus.InProgress);
        viewed.StartedAt.ShouldBe(Now);
        IReadOnlyList<ViewedChapter> chapters =
        [
            new ViewedChapter(Intro, ChapterKind.Text, ProgressPercent.Complete, ChapterCompletion.Completed),
            new ViewedChapter(Handbook, ChapterKind.Pdf, ProgressPercent.From(40), ChapterCompletion.Open),
            new ViewedChapter(Film, ChapterKind.Video, ProgressPercent.None, ChapterCompletion.Open),
        ];
        viewed.Chapters.ShouldBe(chapters, ignoreOrder: true);
    }

    /// <summary>A stream older than the projection leaves a view with no learner; no read may answer it.</summary>
    [Fact]
    public void A_view_that_never_saw_its_session_start_is_no_session() =>
        new LearningSessionView { Id = Guid.CreateVersion7(), Status = SessionStatus.Finished }.ToViewedSession().ShouldBeNull();

    [Fact]
    public void The_view_follows_progress_completion_reopening_and_finishing()
    {
        var session = Start();

        CompleteAll(session);
        ShouldMatch(
            LearningSessionViews.Project(Pending(session)),
            session,
            (Intro, 100),
            (Handbook, 100),
            (Film, 100));

        session.ReopenChapters(ExhaustionNotice.From(Guid.CreateVersion7()), [Film], Later);
        ShouldMatch(LearningSessionViews.Project(Pending(session)), session, (Intro, 100), (Handbook, 100), (Film, 0));

        session.RecordProgress(Film, ProgressPercent.Complete, FilmDuration, Rewatched);
        session.Finish(Rewatched);
        ShouldMatch(
            LearningSessionViews.Project(Pending(session)),
            session,
            (Intro, 100),
            (Handbook, 100),
            (Film, 100));
    }

    [Fact]
    public void A_noted_lock_leaves_the_view_as_the_reopen_left_it()
    {
        var session = Start();
        CompleteAll(session);
        session.ReopenChapters(ExhaustionNotice.From(Guid.CreateVersion7()), [Film], Now);
        List<IDomainEvent> reopened = [.. Pending(session).Where(domainEvent => domainEvent is not ExhaustionNoted)];
        var before = LearningSessionViews.Project(reopened);

        IEnumerable<IDomainEvent> stream = [.. reopened, new ExhaustionNoted(
            session.Id,
            ExhaustionNotice.From(Guid.CreateVersion7()),
            Now)];
        var after = LearningSessionViews.Project(stream);

        after.Status.ShouldBe(before.Status);
        after.Chapters.Select(chapter => (chapter.ChapterId, chapter.ProgressPercent, chapter.Completed))
            .ShouldBe(
                before.Chapters.Select(chapter => (chapter.ChapterId, chapter.ProgressPercent, chapter.Completed)),
                ignoreOrder: true);
    }

    private static void ShouldMatch(
        LearningSessionView view,
        LearningSession session,
        params (ChapterIdentifier Chapter, int Progress)[] progress)
    {
        view.Status.ShouldBe(session.Status);
        view.Chapters.Where(chapter => chapter.Completed).Select(chapter => chapter.ChapterId)
            .ShouldBe(session.CompletedChapters.Select(chapter => chapter.Value), ignoreOrder: true);
        view.Chapters.Select(chapter => (chapter.ChapterId, chapter.ProgressPercent))
            .ShouldBe(progress.Select(expected => (expected.Chapter.Value, expected.Progress)), ignoreOrder: true);
    }

    private static LearningSession Start() =>
        LearningSession.Start(
            LearningSessionIdentifier.New(),
            PersonIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            textChapters: [Intro],
            pdfChapters: [Handbook],
            videoChapters: [Film],
            Now);

    private static void CompleteAll(LearningSession session)
    {
        session.RecordProgress(Intro, ProgressPercent.Complete, null, Now);
        session.RecordProgress(Handbook, ProgressPercent.Complete, null, Now);
        session.RecordProgress(Film, ProgressPercent.Complete, FilmDuration, Later);
    }

    private static IReadOnlyList<IDomainEvent> Pending(LearningSession session) => ((IEventSourced)session).PendingEvents;
}
