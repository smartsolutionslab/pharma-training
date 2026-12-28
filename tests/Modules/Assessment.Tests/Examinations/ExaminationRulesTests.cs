using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>
/// #696: the examination keeps its own rules, so an event that breaks them never lands in its stream. An answer chooses
/// only the question's own options, and one at most for a single-choice question; an unlock needs a completion that
/// occurred after the exhaustion.
/// </summary>
public class ExaminationRulesTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly CourseVersionIdentifier Version = CourseVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Hygiene = ChapterIdentifier.From(Guid.CreateVersion7());

    // Q1 single choice: A right, D wrong.
    private static readonly AnswerOptionIdentifier A = NewOption(), D = NewOption();
    private static readonly QuestionVersionIdentifier Q1 = QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private static readonly DefinedQuestion[] Questions = [new DefinedQuestion(Q1, Hygiene, [A, D], [A])];

    private static readonly TestDefinition Definition = new(
        Version,
        Questions,
        ScorePercent.From(100),
        AttemptNumber.From(3));

    [Fact]
    public void An_answer_with_an_option_of_another_question_is_refused()
    {
        var examination = Open();
        examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);

        var answered = examination.Answer(Q1, [NewOption()], Answerables.Of(Definition), Now);

        (answered is ExaminationError).ShouldBeTrue("an option the question does not offer was accepted");
        answered.Refusal.ShouldBeOfType<OptionNotInQuestion>().Question.ShouldBe(Q1);
    }

    [Fact]
    public void A_second_option_to_a_single_choice_question_is_refused()
    {
        var examination = Open();
        examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);

        var answered = examination.Answer(Q1, [A, D], Answerables.Of(Definition), Now);

        (answered is ExaminationError).ShouldBeTrue("two options were accepted for a single-choice question");
        answered.Refusal.ShouldBeOfType<SingleChoiceTakesOneOption>().Question.ShouldBe(Q1);
    }

    [Fact]
    public void A_completion_that_did_not_occur_after_the_exhaustion_unlocks_nothing()
    {
        var examination = Exhausted();

        var unlocked = examination.Unlock(Timestamp.From(Now.Value.AddMinutes(-1)), Now);

        examination.Status.ShouldBe(
            ExaminationStatus.Exhausted,
            "a completion before the exhaustion unlocked new attempts");
        unlocked.Refusal.ShouldBeOfType<CompletionPredatesExhaustion>().ExhaustedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_completion_at_the_instant_of_the_exhaustion_unlocks_nothing() =>
        Exhausted().Unlock(Now, Now).Refusal.ShouldBeOfType<CompletionPredatesExhaustion>();

    [Fact]
    public void A_completion_after_the_exhaustion_unlocks_three_new_attempts()
    {
        var examination = Exhausted();
        var later = Timestamp.From(Now.Value.AddMinutes(1));

        (examination.Unlock(later, later) is Unit).ShouldBeTrue();

        examination.Status.ShouldBe(ExaminationStatus.Unlocked);
        examination.AttemptsSinceUnlock.ShouldBeEmpty();
    }

    [Fact]
    public void A_completion_for_an_examination_that_is_not_exhausted_changes_nothing()
    {
        var examination = Open();

        (examination.Unlock(Now, Now) is Unit).ShouldBeTrue();

        examination.Status.ShouldBe(ExaminationStatus.Unlocked);
    }

    [Fact]
    public void One_option_of_the_question_is_a_single_choice_answer()
    {
        var examination = Open();
        examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);

        (examination.Answer(Q1, [A], Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();
    }

    [Fact]
    public void A_question_of_the_attempt_missing_from_the_versions_questions_is_a_bug()
    {
        var examination = Open();
        examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);

        Should.Throw<InvalidOperationException>(() => examination.Answer(Q1, [A], [], Now));
    }

    private static Examination Exhausted()
    {
        var examination = Open();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);
            examination.Answer(Q1, [D], Answerables.Of(Definition), Now);
            examination.Submit(Definition, Now);
        }

        examination.Status.ShouldBe(ExaminationStatus.Exhausted);
        return examination;
    }

    private static Examination Open() =>
        Examination.Open(
            ExaminationIdentifier.New(),
            LearningSessionIdentifier.From(Guid.CreateVersion7()),
            PersonIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            Version,
            Now);

    private static AnswerOptionIdentifier NewOption() => AnswerOptionIdentifier.From(Guid.CreateVersion7());
}
