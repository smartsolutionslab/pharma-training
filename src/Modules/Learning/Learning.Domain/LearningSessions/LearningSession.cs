using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>
/// One learner working through one course version, from the first chapter until the test is passed.
/// A new year's repetition is a new session; a finished one never changes again.
/// </summary>
public sealed class LearningSession : EventSourcedAggregate<LearningSessionIdentifier>
{
    private readonly Dictionary<ChapterIdentifier, ChapterKind> chapters = [];
    private readonly Dictionary<ChapterIdentifier, ProgressPercent> progress = [];
    private readonly HashSet<ChapterIdentifier> completed = [];
    private readonly HashSet<ExhaustionNotice> notices = [];

    // The session's clock for the video pace (ADR 0024): its last recorded activity, moved only by what is stored.
    private Timestamp? lastRecordedAt;

    // Set by SessionStarted, the first event of every session's stream; an empty session holds none until it is applied.
    private PersonIdentifier? learner;
    private CourseIdentifier? course;
    private CourseVersionIdentifier? courseVersion;

    // Only loading creates an empty session, which its first event fills.
    private LearningSession()
    {
    }

    public PersonIdentifier Learner => learner ?? throw NotStarted();

    public CourseIdentifier Course => course ?? throw NotStarted();

    public CourseVersionIdentifier CourseVersion => courseVersion ?? throw NotStarted();

    public SessionStatus Status { get; private set; }

    public IReadOnlyCollection<ChapterIdentifier> CompletedChapters => completed;

    private Timestamp LastRecordedAt => lastRecordedAt ?? throw NotStarted();

    /// <summary>
    /// Starts a session. "At most one unfinished session per learner and course version" spans streams:
    /// the Application looks it up first (a Marten projection keyed by learner and version).
    /// </summary>
    public static LearningSession Start(
        LearningSessionIdentifier id,
        PersonIdentifier learner,
        CourseIdentifier course,
        CourseVersionIdentifier courseVersion,
        IReadOnlyList<ChapterIdentifier> textChapters,
        IReadOnlyList<ChapterIdentifier> pdfChapters,
        IReadOnlyList<ChapterIdentifier> videoChapters,
        Timestamp now)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(learner).IsNotNull();
        Ensure.That(course).IsNotNull();
        Ensure.That(courseVersion).IsNotNull();
        Ensure.That(textChapters).IsNotNull();
        Ensure.That(pdfChapters).IsNotNull();
        Ensure.That(videoChapters).IsNotNull();
        Ensure.That(now).IsNotNull();

        var session = new LearningSession();
        var sessionStarted = new SessionStarted(
            id,
            learner,
            course,
            courseVersion,
            textChapters,
            pdfChapters,
            videoChapters,
            now);
        session.Raise(sessionStarted);
        return session;
    }

    /// <summary>
    /// The client reports progress in batches (on pause, at the end of a chapter, at most every 30 s).
    /// Only real progress is stored, so a replayed or older report changes nothing. A video's gain is refused with
    /// <see cref="ProgressTooFast"/> when watching it at 1.25 times speed does not fit into the time since the session's
    /// last recorded progress in any chapter (ADR 0024); the duration comes from the caller, none for text and PDF.
    /// </summary>
    public Result<Unit, RecordProgressError> RecordProgress(
        ChapterIdentifier chapter,
        ProgressPercent reported,
        VideoDuration? duration,
        Timestamp now)
    {
        Ensure.That(chapter).IsNotNull();
        Ensure.That(reported).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Status == SessionStatus.Finished) return LearningSessionErrors.FinishedAlready(Id);

        if (!chapters.TryGetValue(chapter, out var kind)) return LearningSessionErrors.ChapterNotInCourse(Id, chapter);

        if (reported <= progress[chapter]) return Unit.Value;

        if (kind == ChapterKind.Video)
        {
            // Learning's copy refuses a video chapter without a duration, so its absence here is broken data.
            if (duration is not { } durationValue)
            {
                throw new InvalidOperationException($"Session {Id.Value} has no duration for its video chapter {chapter.Value}.");
            }

            if (!VideoPace.Allows(progress[chapter], reported, durationValue, LastRecordedAt, now))
            {
                return LearningSessionErrors.ProgressTooFast(Id, chapter);
            }
        }

        Raise(new ChapterProgressRecorded(Id, chapter, reported, now));

        if (!completed.Contains(chapter) && reported >= CompletionRule.ThresholdFor(kind))
        {
            Raise(new ChapterCompleted(Id, chapter, now));
        }

        if (Status == SessionStatus.InProgress && completed.Count == chapters.Count)
        {
            Raise(new ContentCompleted(Id, Learner, Course, CourseVersion, now));
        }

        return Unit.Value;
    }

    /// <summary>
    /// Three failed attempts (AttemptsExhausted): the chapters of the wrongly answered questions open again,
    /// and the test unlocks only once they are worked through anew. The notice names the announcement, and the session
    /// notes it in the same append, so the same lock delivered again acts once, even after its chapters were worked
    /// through again (ADR 0025). A finished session ignores every lock; a lock naming a chapter the session does not have
    /// is refused and changes nothing.
    /// </summary>
    public Result<Unit, DomainError> ReopenChapters(
        ExhaustionNotice notice,
        IReadOnlyList<ChapterIdentifier> failedChapters,
        Timestamp now)
    {
        Ensure.That(notice).IsNotNull();
        Ensure.That(failedChapters).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Status == SessionStatus.Finished)
        {
            // A passed test outranks a late lock.
            return Unit.Value;
        }

        if (notices.Contains(notice))
        {
            // This lock was delivered before.
            return Unit.Value;
        }

        var outside = failedChapters.FirstOrDefault(chapter => !chapters.ContainsKey(chapter));
        if (outside is not null) return LearningSessionErrors.FailedChapterNotInCourse(Id, outside);

        var toReopen = failedChapters.Where(completed.Contains).Distinct().ToList();
        if (toReopen.Count > 0)
        {
            Raise(new ChaptersReopened(Id, toReopen, now));
        }

        // Noted even when nothing reopens, so a redelivery never reopens what the learner completed meanwhile.
        Raise(new ExhaustionNoted(Id, notice, now));
        return Unit.Value;
    }

    /// <summary>The test was passed (TestPassed). Idempotent.</summary>
    public void Finish(Timestamp now)
    {
        Ensure.That(now).IsNotNull();

        if (Status != SessionStatus.Finished)
        {
            Raise(new SessionFinished(Id, now));
        }
    }

    // Apply: the only place state changes; replaying the stream rebuilds the same session.
    private void Apply(SessionStarted started)
    {
        Id = started.Session;
        learner = started.Learner;
        course = started.Course;
        courseVersion = started.CourseVersion;
        Status = SessionStatus.InProgress;
        lastRecordedAt = started.StartedAt;

        foreach (var chapter in started.TextChapters)
        {
            chapters[chapter] = ChapterKind.Text;
        }

        foreach (var chapter in started.PdfChapters)
        {
            chapters[chapter] = ChapterKind.Pdf;
        }

        foreach (var chapter in started.VideoChapters)
        {
            chapters[chapter] = ChapterKind.Video;
        }

        foreach (var chapter in chapters.Keys)
        {
            progress[chapter] = ProgressPercent.None;
        }
    }

    private void Apply(ChapterProgressRecorded recorded)
    {
        progress[recorded.Chapter] = recorded.Progress;
        lastRecordedAt = recorded.RecordedAt;
    }

    private void Apply(ChapterCompleted chapterCompleted) => completed.Add(chapterCompleted.Chapter);

    private void Apply(ContentCompleted contentCompleted) => Status = SessionStatus.ContentCompleted;

    private void Apply(ChaptersReopened reopened)
    {
        foreach (var chapter in reopened.Chapters)
        {
            completed.Remove(chapter);
            progress[chapter] = ProgressPercent.None;
        }

        Status = SessionStatus.InProgress;

        // The pace never measures from an instant before one already recorded (ADR 0024): a reopening stamped by an
        // instance whose clock runs behind leaves the clock where the last progress put it.
        if (reopened.ReopenedAt > LastRecordedAt)
        {
            lastRecordedAt = reopened.ReopenedAt;
        }
    }

    private void Apply(SessionFinished finished) => Status = SessionStatus.Finished;

    private void Apply(ExhaustionNoted noted) => notices.Add(noted.Notice);

    private static InvalidOperationException NotStarted() =>
        new("A learning session's stream begins with SessionStarted; this one was loaded without it.");
}
