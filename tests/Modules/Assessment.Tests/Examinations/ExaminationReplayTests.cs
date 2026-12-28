using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>A stored examination is loaded by replaying its events: the replay must rebuild what raising them built.</summary>
public class ExaminationReplayTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly CourseVersionIdentifier Version = CourseVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly AnswerOptionIdentifier Right = AnswerOptionIdentifier.From(Guid.CreateVersion7());
    private static readonly AnswerOptionIdentifier Wrong = AnswerOptionIdentifier.From(Guid.CreateVersion7());
    private static readonly QuestionVersionIdentifier Question = QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private static readonly DefinedQuestion[] Questions =
    [
        new DefinedQuestion(Question, ChapterIdentifier.From(Guid.CreateVersion7()), [Right, Wrong], [Right]),
    ];

    private static readonly TestDefinition Definition = new(
        Version,
        Questions,
        ScorePercent.From(100),
        AttemptNumber.From(3));

    // Two questions in two chapters, for replays that must keep which chapters failed.
    private static readonly ChapterIdentifier Hygiene = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Gloves = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly QuestionVersionIdentifier HygieneQuestion = QuestionVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly QuestionVersionIdentifier GlovesQuestion = QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private static readonly DefinedQuestion[] TwoChapterQuestions =
    [
        new DefinedQuestion(HygieneQuestion, Hygiene, [Right, Wrong], [Right]),
        new DefinedQuestion(GlovesQuestion, Gloves, [Right, Wrong], [Right]),
    ];

    private static readonly TestDefinition TwoChapters = new(
        Version,
        TwoChapterQuestions,
        ScorePercent.From(100),
        AttemptNumber.From(3));

    [Fact]
    public void Replaying_the_stored_events_rebuilds_the_same_examination()
    {
        var examination = Open();
        Attempt(examination, Wrong);
        Attempt(examination, Wrong);
        Attempt(examination, Right);

        var replayed = Replay(examination);

        replayed.Id.ShouldBe(examination.Id);
        replayed.Status.ShouldBe(ExaminationStatus.Passed);
        replayed.Status.ShouldBe(examination.Status);
        replayed.Session.ShouldBe(examination.Session);
        replayed.Learner.ShouldBe(examination.Learner);
        replayed.Course.ShouldBe(examination.Course);
        replayed.CourseVersion.ShouldBe(examination.CourseVersion);
        replayed.Attempts.Select(attempt => (attempt.Id, attempt.Number, Closed(attempt).Score, Closed(attempt).Outcome)).ShouldBe(
        [
            (examination.Attempts[0].Id, AttemptNumber.From(1), ScorePercent.From(0), AttemptOutcome.Failed),
            (examination.Attempts[1].Id, AttemptNumber.From(2), ScorePercent.From(0), AttemptOutcome.Failed),
            (examination.Attempts[2].Id, AttemptNumber.From(3), ScorePercent.From(100), AttemptOutcome.Passed),
        ]);
    }

    [Fact]
    public void Replaying_after_an_unlock_numbers_the_next_attempt_first()
    {
        var examination = Open();
        Attempt(examination, Wrong);
        Attempt(examination, Wrong);
        Attempt(examination, Wrong);
        (examination.Unlock(Timestamp.From(Now.Value.AddMinutes(1)), Now) is Unit).ShouldBeTrue();

        var replayed = Replay(examination);

        replayed.Status.ShouldBe(ExaminationStatus.Unlocked);
        (replayed.StartAttempt(AttemptIdentifier.New(), [Question], Now) is AttemptIdentifier).ShouldBeTrue();
        replayed.Attempts[^1].Number.ShouldBe(AttemptNumber.First);
    }

    [Fact]
    public void Replaying_an_open_attempt_keeps_its_answers_for_the_submit()
    {
        var examination = Open();
        (examination.StartAttempt(
            AttemptIdentifier.New(),
            [GlovesQuestion, HygieneQuestion],
            Now) is AttemptIdentifier).ShouldBeTrue();
        (examination.Answer(HygieneQuestion, [Right], Answerables.Of(TwoChapters), Now) is Unit).ShouldBeTrue();
        (examination.Answer(GlovesQuestion, [Right], Answerables.Of(TwoChapters), Now) is Unit).ShouldBeTrue();

        var replayed = Replay(examination);

        replayed.Status.ShouldBe(ExaminationStatus.InAttempt);
        replayed.Submit(TwoChapters, Now).Value.ShouldBe(AttemptOutcome.Passed);
        replayed.Status.ShouldBe(ExaminationStatus.Passed);
    }

    [Fact]
    public void Replaying_two_failed_attempts_keeps_their_chapters_for_the_exhaustion()
    {
        var examination = Open();
        Fail(examination, wrong: HygieneQuestion);
        Fail(examination, wrong: GlovesQuestion);

        var replayed = Replay(examination);
        Fail(replayed, wrong: HygieneQuestion);

        replayed.Status.ShouldBe(ExaminationStatus.Exhausted);
        ((IEventSourced)replayed).PendingEvents.OfType<ExaminationExhausted>().ShouldHaveSingleItem()
            .FailedChapters.ShouldBe([Hygiene, Gloves], ignoreOrder: true);
    }

    [Fact]
    public void Replaying_rebuilds_the_current_attempt_its_answers_and_the_chapters_to_relearn()
    {
        var open = Open();
        var attempt = AttemptIdentifier.New();
        (open.StartAttempt(attempt, [GlovesQuestion, HygieneQuestion], Now) is AttemptIdentifier).ShouldBeTrue();
        (open.Answer(HygieneQuestion, [Wrong], Answerables.Of(TwoChapters), Now) is Unit).ShouldBeTrue();
        (open.Answer(HygieneQuestion, [Right], Answerables.Of(TwoChapters), Now) is Unit).ShouldBeTrue();
        var exhausted = Open();
        Fail(exhausted, wrong: HygieneQuestion);
        Fail(exhausted, wrong: GlovesQuestion);
        Fail(exhausted, wrong: HygieneQuestion);

        var replayedOpen = Replay(open);
        var replayedExhausted = Replay(exhausted);

        var current = replayedOpen.CurrentAttempt.ShouldNotBeNull();
        current.Id.ShouldBe(attempt);
        current.Questions.ShouldBe([GlovesQuestion, HygieneQuestion]);
        current.Answers[HygieneQuestion].ShouldBe([Right]);
        current.Answers.ContainsKey(GlovesQuestion).ShouldBeFalse();
        replayedOpen.AttemptsSinceUnlock.ShouldHaveSingleItem().Id.ShouldBe(attempt);
        replayedOpen.ChaptersToRelearn.ShouldBeEmpty();

        replayedExhausted.CurrentAttempt.ShouldBeNull();
        replayedExhausted.AttemptsSinceUnlock.Select(failed => failed.FailedChapters.ShouldHaveSingleItem()).ShouldBe([Hygiene, Gloves, Hygiene]);
        replayedExhausted.ChaptersToRelearn.ShouldBe([Hygiene, Gloves], ignoreOrder: true);
    }

    [Fact]
    public void Replaying_an_exhausted_examination_restores_when_it_was_exhausted()
    {
        var examination = Open();
        Attempt(examination, Wrong);
        Attempt(examination, Wrong);
        Attempt(examination, Wrong);

        var replayed = Replay(examination);

        replayed.ExhaustedAt.ShouldBeOfType<LastExhaustedAt>();
        replayed.ExhaustedAt.ShouldBe(examination.ExhaustedAt);
    }

    private static AttemptClosed Closed(TestAttempt attempt) => attempt.State.ShouldBeOfType<AttemptClosed>();

    private static Examination Open() =>
        Examination.Open(
            ExaminationIdentifier.New(),
            LearningSessionIdentifier.From(Guid.CreateVersion7()),
            PersonIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            Version,
            Now);

    private static void Attempt(
        Examination examination,
        AnswerOptionIdentifier chosen)
    {
        (examination.StartAttempt(AttemptIdentifier.New(), [Question], Now) is AttemptIdentifier).ShouldBeTrue();
        (examination.Answer(Question, [chosen], Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();
        (examination.Submit(Definition, Now) is AttemptOutcome).ShouldBeTrue();
    }

    private static void Fail(
        Examination examination,
        QuestionVersionIdentifier wrong)
    {
        (examination.StartAttempt(
            AttemptIdentifier.New(),
            [HygieneQuestion, GlovesQuestion],
            Now) is AttemptIdentifier).ShouldBeTrue();
        (examination.Answer(
            HygieneQuestion,
            [wrong == HygieneQuestion ? Wrong : Right],
            Answerables.Of(TwoChapters),
            Now) is Unit).ShouldBeTrue();
        (examination.Answer(
            GlovesQuestion,
            [wrong == GlovesQuestion ? Wrong : Right],
            Answerables.Of(TwoChapters),
            Now) is Unit).ShouldBeTrue();
        examination.Submit(TwoChapters, Now).Value.ShouldBe(AttemptOutcome.Failed);
    }

    private static Examination Replay(Examination examination)
    {
        var replayed = (Examination)Activator.CreateInstance(typeof(Examination), nonPublic: true)!;
        ((IEventSourced)replayed).Replay(((IEventSourced)examination).PendingEvents);
        return replayed;
    }
}
