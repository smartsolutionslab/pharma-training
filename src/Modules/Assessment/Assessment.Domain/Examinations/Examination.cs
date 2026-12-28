using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>
/// The examination of one learning session, not the single attempt: "at most three attempts" spans every attempt, so
/// they share one consistency boundary. Scoring is on the server, without partial credit.
/// </summary>
public sealed class Examination : EventSourcedAggregate<ExaminationIdentifier>
{
    private readonly List<TestAttempt> attempts = [];
    private readonly List<TestAttempt> attemptsSinceUnlock = [];

    // Only loading creates an empty examination, which its first event fills.
    private Examination()
    {
    }

    public LearningSessionIdentifier Session
    {
        get => field ?? throw NotOpened();
        private set;
    }

    public PersonIdentifier Learner
    {
        get => field ?? throw NotOpened();
        private set;
    }

    public CourseIdentifier Course
    {
        get => field ?? throw NotOpened();
        private set;
    }

    public CourseVersionIdentifier CourseVersion
    {
        get => field ?? throw NotOpened();
        private set;
    }

    public ExaminationStatus Status { get; private set; }

    /// <summary>When the examination was last exhausted; <see cref="NeverExhausted"/> until it first is. A completion published after it unlocks (docs/adr/0012).</summary>
    public LastExhaustion ExhaustedAt { get; private set; } = new NeverExhausted();

    public IReadOnlyList<TestAttempt> Attempts => attempts;

    /// <summary>The open attempt, or none.</summary>
    public TestAttempt? CurrentAttempt => attempts.LastOrDefault(attempt => attempt.State is AttemptOpen);

    /// <summary>The attempts since the examination was opened or last unlocked, oldest first, the open one included.</summary>
    public IReadOnlyList<TestAttempt> AttemptsSinceUnlock => attemptsSinceUnlock;

    /// <summary>Every chapter failed since the last unlock, once the examination is exhausted; none otherwise.</summary>
    public IReadOnlyList<ChapterIdentifier> ChaptersToRelearn { get; private set; } = [];

    /// <summary>First ContentCompleted of a session: the examination exists and is unlocked.</summary>
    public static Examination Open(
        ExaminationIdentifier id,
        LearningSessionIdentifier session,
        PersonIdentifier learner,
        CourseIdentifier course,
        CourseVersionIdentifier courseVersion,
        Timestamp now)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(session).IsNotNull();
        Ensure.That(learner).IsNotNull();
        Ensure.That(course).IsNotNull();
        Ensure.That(courseVersion).IsNotNull();
        Ensure.That(now).IsNotNull();

        var examination = new Examination();
        examination.Raise(new ExaminationOpened(id, session, learner, course, courseVersion, now));
        return examination;
    }

    /// <summary>
    /// ContentCompleted again after the reopened chapters were worked through: three new attempts. Only a completion that
    /// occurred after the exhaustion unlocks, so a redelivered or replayed older one grants nothing (docs/adr/0012, #696).
    /// For an examination that is not exhausted this changes nothing.
    /// </summary>
    /// <param name="completedAt">When the content was completed, as the completion's publisher recorded it.</param>
    /// <param name="now">When the examination unlocks.</param>
    public Result<Unit, ExaminationError> Unlock(
        Timestamp completedAt,
        Timestamp now)
    {
        Ensure.That(completedAt).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Status != ExaminationStatus.Exhausted || ExhaustedAt is not LastExhaustedAt { Instant: var exhaustedAt })
        {
            return Unit.Value;
        }

        if (completedAt <= exhaustedAt)
        {
            return ExaminationErrors.CompletionPredatesExhaustion(Id, completedAt, exhaustedAt);
        }

        Raise(new ExaminationUnlocked(Id, now));
        return Unit.Value;
    }

    /// <param name="attempt">The new attempt's id.</param>
    /// <param name="shuffledQuestions">The definition's questions in this attempt's random order (shuffled by the Application), at least one.</param>
    /// <param name="now">When the attempt starts.</param>
    public Result<AttemptIdentifier, ExaminationError> StartAttempt(
        AttemptIdentifier attempt,
        IReadOnlyList<QuestionVersionIdentifier> shuffledQuestions,
        Timestamp now)
    {
        Ensure.That(attempt).IsNotNull();
        Ensure.That(shuffledQuestions).IsNotNull();
        Ensure.That(shuffledQuestions.Count, nameof(shuffledQuestions)).AtLeast(1);
        Ensure.That(now).IsNotNull();

        if (Status != ExaminationStatus.Unlocked) return ExaminationErrors.NotUnlocked(Id, Status);

        var number = attemptsSinceUnlock.Count == 0 ? AttemptNumber.First : attemptsSinceUnlock[^1].Number.Next();
        Raise(new AttemptStarted(Id, attempt, number, [.. shuffledQuestions], now));
        return attempt;
    }

    /// <summary>
    /// Records the answer to a question of the open attempt: only the question's own options, and exactly one for a single
    /// choice question, so an answer that breaks either never lands in the stream (#696).
    /// </summary>
    /// <param name="question">The question answered.</param>
    /// <param name="chosen">The options chosen.</param>
    /// <param name="questions">The version's questions as an answer may choose from them; the attempt's are among them.</param>
    /// <param name="now">When the answer was given.</param>
    public Result<Unit, ExaminationError> Answer(
        QuestionVersionIdentifier question,
        IReadOnlyList<AnswerOptionIdentifier> chosen,
        IReadOnlyCollection<AnswerableQuestion> questions,
        Timestamp now)
    {
        Ensure.That(question).IsNotNull();
        Ensure.That(chosen).IsNotNull();
        Ensure.That(questions).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (CurrentAttempt is not { } attempt) return ExaminationErrors.NoOpenAttempt(Id);

        if (!attempt.Questions.Contains(question)) return ExaminationErrors.QuestionNotInAttempt(Id, question);

        // The attempt's questions come from the version's definition: one missing from it is a bug, not a caller's error.
        var answerable = questions.SingleOrDefault(candidate => candidate.Question == question)
            ?? throw new InvalidOperationException(
                $"The question {question} of the open attempt of examination {Id} is not among its version's questions.");
        var foreign = chosen.FirstOrDefault(option => !answerable.Options.Contains(option));
        if (foreign is not null) return ExaminationErrors.OptionNotInQuestion(Id, question, foreign);

        if (answerable.Choice == QuestionChoice.SingleChoice && chosen.Count > 1)
        {
            return ExaminationErrors.SingleChoiceTakesOneOption(Id, question);
        }

        Raise(new QuestionAnswered(Id, attempt.Id, question, [.. chosen], now));
        return Unit.Value;
    }

    /// <summary>Scores the open attempt on the server against the version's definition. Unanswered questions are wrong.</summary>
    public Result<AttemptOutcome, ExaminationError> Submit(
        TestDefinition definition,
        Timestamp now)
    {
        Ensure.That(definition).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (CurrentAttempt is not { } attempt) return ExaminationErrors.NoOpenAttempt(Id);

        if (definition.CourseVersion != CourseVersion)
        {
            return ExaminationErrors.DefinitionOfAnotherVersion(Id, definition.CourseVersion);
        }

        var wrong = attempt.Questions
            .Where(question => !attempt.Answers.TryGetValue(question, out var chosen)
                               || definition.Judge(question, chosen) == AnswerVerdict.Wrong)
            .ToList();

        var score = ScorePercent.Of(
            QuestionCount.From(attempt.Questions.Count - wrong.Count),
            QuestionCount.From(attempt.Questions.Count));
        var outcome = score >= definition.PassingScore ? AttemptOutcome.Passed : AttemptOutcome.Failed;
        var failedChapters = wrong.Select(definition.ChapterOf).Distinct().ToList();

        Raise(new AttemptSubmitted(Id, attempt.Id, score, outcome, failedChapters, now));

        if (outcome == AttemptOutcome.Passed)
        {
            Raise(new ExaminationPassed(Id, Session, Learner, Course, CourseVersion, attempt.Id, score, now));
        }
        else if (attempt.Number >= definition.MaxAttempts)
        {
            var allFailedChapters = attemptsSinceUnlock
                .Where(earlier => earlier.Id != attempt.Id)
                .SelectMany(earlier => earlier.FailedChapters)
                .Concat(failedChapters)
                .Distinct()
                .ToList();
            Raise(new ExaminationExhausted(Id, Session, Learner, CourseVersion, allFailedChapters, now));
        }

        return outcome;
    }

    private static InvalidOperationException NotOpened() =>
        new("The examination has no events yet; its first one, ExaminationOpened, fills it.");

    // Apply: the only place state changes; replaying the stream rebuilds the same examination.
    private void Apply(ExaminationOpened opened)
    {
        Id = opened.Examination;
        Session = opened.Session;
        Learner = opened.Learner;
        Course = opened.Course;
        CourseVersion = opened.CourseVersion;
        Status = ExaminationStatus.Unlocked;
    }

    private void Apply(ExaminationUnlocked unlocked)
    {
        attemptsSinceUnlock.Clear();
        ChaptersToRelearn = [];
        Status = ExaminationStatus.Unlocked;
    }

    private void Apply(AttemptStarted started)
    {
        var attempt = new TestAttempt(started.Attempt, started.Number, started.Questions);
        attempts.Add(attempt);
        attemptsSinceUnlock.Add(attempt);
        Status = ExaminationStatus.InAttempt;
    }

    private void Apply(QuestionAnswered answered) =>
        attempts.Single(attempt => attempt.Id == answered.Attempt).Answer(answered.Question, answered.Chosen);

    private void Apply(AttemptSubmitted submitted)
    {
        attempts.Single(attempt => attempt.Id == submitted.Attempt).Close(
            submitted.Score,
            submitted.Outcome,
            submitted.FailedChapters);
        Status = ExaminationStatus.Unlocked;
    }

    private void Apply(ExaminationPassed passed) => Status = ExaminationStatus.Passed;

    private void Apply(ExaminationExhausted exhausted)
    {
        ChaptersToRelearn = exhausted.FailedChapters;
        Status = ExaminationStatus.Exhausted;
        ExhaustedAt = exhausted.ExhaustedAt;
    }
}
