// Assessment — behaviour of the event-sourced Examination aggregate.

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

public class ExaminationTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    /// <summary>A completion after the exhaustion at <see cref="Now"/>, which unlocks (#696).</summary>
    private static readonly Timestamp Later = Timestamp.From(Now.Value.AddMinutes(1));
    private static readonly CourseVersionIdentifier Version = CourseVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Hygiene = ChapterIdentifier.From(Guid.CreateVersion7());
    private static readonly ChapterIdentifier Gloves = ChapterIdentifier.From(Guid.CreateVersion7());

    // Q1 single choice (Hygiene): A right. Q2 multiple choice (Gloves): B and C right.
    private static readonly AnswerOptionIdentifier A = NewOption(), B = NewOption(), C = NewOption(), D = NewOption();
    private static readonly QuestionVersionIdentifier Q1 = QuestionVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly QuestionVersionIdentifier Q2 = QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private static readonly DefinedQuestion[] Questions =
    [
        new DefinedQuestion(Q1, Hygiene, [A, D], [A]),
        new DefinedQuestion(Q2, Gloves, [B, C, D], [B, C]),
    ];

    private static readonly TestDefinition Definition = new(
        Version,
        Questions,
        ScorePercent.From(100),
        AttemptNumber.From(3));

    [Fact]
    public void A_new_examination_is_unlocked()
    {
        Open().Status.ShouldBe(ExaminationStatus.Unlocked);
    }

    [Fact]
    public void Only_one_attempt_runs_at_a_time()
    {
        var examination = Open();
        StartAttempt(examination);

        examination.StartAttempt(
            AttemptIdentifier.New(),
            [Q1, Q2],
            Now).Refusal.ShouldBeOfType<ExaminationNotUnlocked>();
    }

    [Fact]
    public void Exactly_the_right_options_pass()
    {
        var examination = Open();
        StartAttempt(examination);
        examination.Answer(Q1, [A], Answerables.Of(Definition), Now);
        examination.Answer(Q2, [C, B], Answerables.Of(Definition), Now);

        examination.Submit(Definition, Now).Value.ShouldBe(AttemptOutcome.Passed);

        examination.Status.ShouldBe(ExaminationStatus.Passed);
        Pending(examination).OfType<ExaminationPassed>().ShouldHaveSingleItem().Score.ShouldBe(ScorePercent.From(100));
    }

    [Fact]
    public void Two_of_three_right_options_earn_no_partial_credit()
    {
        var examination = Open();
        StartAttempt(examination);
        examination.Answer(Q1, [A], Answerables.Of(Definition), Now);
        examination.Answer(Q2, [B], Answerables.Of(Definition), Now);

        examination.Submit(Definition, Now).Value.ShouldBe(AttemptOutcome.Failed);

        Pending(examination).OfType<AttemptSubmitted>().Single().Score.ShouldBe(ScorePercent.From(50));
    }

    [Fact]
    public void An_unanswered_question_is_wrong()
    {
        var examination = Open();
        StartAttempt(examination);
        examination.Answer(Q1, [A], Answerables.Of(Definition), Now);

        examination.Submit(Definition, Now).Value.ShouldBe(AttemptOutcome.Failed);
        Pending(examination).OfType<AttemptSubmitted>().Single().FailedChapters.ShouldBe([Gloves]);
    }

    [Fact]
    public void A_question_from_outside_the_attempt_is_refused()
    {
        var examination = Open();
        examination.StartAttempt(AttemptIdentifier.New(), [Q1], Now);

        examination.Answer(Q2, [B], Answerables.Of(Definition), Now).Refusal.ShouldBeOfType<QuestionNotInAttempt>();
    }

    [Fact]
    public void The_third_failed_attempt_locks_the_examination_and_names_every_failed_chapter()
    {
        var examination = Open();

        Fail(examination, wrong: Q1);
        Fail(examination, wrong: Q2);
        Fail(examination, wrong: Q1);

        examination.Status.ShouldBe(ExaminationStatus.Exhausted);
        Pending(examination).OfType<ExaminationExhausted>().ShouldHaveSingleItem()
            .FailedChapters.ShouldBe([Hygiene, Gloves], ignoreOrder: true);
    }

    [Fact]
    public void A_locked_examination_takes_no_attempt_until_unlocked_and_then_three_more()
    {
        var examination = Open();
        Fail(examination, wrong: Q1);
        Fail(examination, wrong: Q1);
        Fail(examination, wrong: Q1);

        examination.StartAttempt(
            AttemptIdentifier.New(),
            [Q1, Q2],
            Now).Refusal.ShouldBeOfType<ExaminationNotUnlocked>();

        (examination.Unlock(Later, Later) is Unit).ShouldBeTrue();
        StartAttempt(examination);
        examination.Attempts[^1].Number.ShouldBe(AttemptNumber.First);
    }

    [Fact]
    public void A_passed_examination_takes_no_further_attempt()
    {
        var examination = Open();
        StartAttempt(examination);
        examination.Answer(Q1, [A], Answerables.Of(Definition), Now);
        examination.Answer(Q2, [B, C], Answerables.Of(Definition), Now);
        examination.Submit(Definition, Now);

        examination.StartAttempt(
            AttemptIdentifier.New(),
            [Q1, Q2],
            Now).Refusal.ShouldBeOfType<ExaminationNotUnlocked>();
    }

    [Fact]
    public void The_definition_of_another_version_is_refused()
    {
        var examination = Open();
        StartAttempt(examination);
        var other = Definition with { CourseVersion = CourseVersionIdentifier.From(Guid.CreateVersion7()) };

        examination.Submit(other, Now).Refusal.ShouldBeOfType<DefinitionOfAnotherVersion>();
    }

    [Fact]
    public void Changing_the_callers_question_list_after_the_start_changes_neither_the_attempt_nor_its_event()
    {
        var examination = Open();
        List<QuestionVersionIdentifier> shuffled = [Q2, Q1];
        (examination.StartAttempt(AttemptIdentifier.New(), shuffled, Now) is AttemptIdentifier).ShouldBeTrue();

        shuffled.Reverse();
        shuffled.Add(QuestionVersionIdentifier.From(Guid.CreateVersion7()));

        examination.Attempts[^1].Questions.ShouldBe([Q2, Q1]);
        Pending(examination).OfType<AttemptStarted>().ShouldHaveSingleItem().Questions.ShouldBe([Q2, Q1]);
    }

    [Fact]
    public void Changing_the_callers_chosen_options_after_the_answer_changes_neither_the_attempt_nor_its_event()
    {
        var examination = Open();
        StartAttempt(examination);
        List<AnswerOptionIdentifier> chosen = [A];
        (examination.Answer(Q1, chosen, Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();
        (examination.Answer(Q2, [B, C], Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();

        chosen.Add(D);

        Pending(examination).OfType<QuestionAnswered>().First().Chosen.ShouldBe([A]);
        examination.Submit(Definition, Now).Value.ShouldBe(AttemptOutcome.Passed);
    }

    [Fact]
    public void An_open_attempt_is_the_current_attempt_and_none_after_submit()
    {
        var examination = Open();
        examination.CurrentAttempt.ShouldBeNull();
        var attempt = AttemptIdentifier.New();

        (examination.StartAttempt(attempt, [Q2, Q1], Now) is AttemptIdentifier).ShouldBeTrue();

        var current = examination.CurrentAttempt.ShouldNotBeNull();
        current.Id.ShouldBe(attempt);
        current.Questions.ShouldBe([Q2, Q1]);

        examination.Answer(Q1, [A], Answerables.Of(Definition), Now);
        examination.Answer(Q2, [B, C], Answerables.Of(Definition), Now);
        (examination.Submit(Definition, Now) is AttemptOutcome).ShouldBeTrue();

        examination.CurrentAttempt.ShouldBeNull();
    }

    [Fact]
    public void The_current_attempt_shows_the_last_answer_to_each_question()
    {
        var examination = Open();
        StartAttempt(examination);

        (examination.Answer(Q1, [D], Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();
        (examination.Answer(Q1, [A], Answerables.Of(Definition), Now) is Unit).ShouldBeTrue();

        var answers = examination.CurrentAttempt.ShouldNotBeNull().Answers;
        answers[Q1].ShouldBe([A]);
        answers.ContainsKey(Q2).ShouldBeFalse();
    }

    [Fact]
    public void A_failed_attempt_keeps_its_failed_chapters()
    {
        var examination = Open();

        Fail(examination, wrong: Q1);

        examination.AttemptsSinceUnlock.ShouldHaveSingleItem().FailedChapters.ShouldBe([Hygiene]);
    }

    [Fact]
    public void The_attempts_since_unlock_restart_after_an_unlock()
    {
        var examination = Open();
        Fail(examination, wrong: Q1);
        Fail(examination, wrong: Q2);
        Fail(examination, wrong: Q1);
        examination.AttemptsSinceUnlock.Select(attempt => attempt.FailedChapters.ShouldHaveSingleItem()).ShouldBe([Hygiene, Gloves, Hygiene]);

        (examination.Unlock(Later, Later) is Unit).ShouldBeTrue();

        examination.AttemptsSinceUnlock.ShouldBeEmpty();
        StartAttempt(examination);
        examination.AttemptsSinceUnlock.ShouldHaveSingleItem().Number.ShouldBe(AttemptNumber.First);
        examination.Attempts.Count.ShouldBe(4);
    }

    [Fact]
    public void An_exhausted_examination_names_every_chapter_to_relearn_until_it_is_unlocked()
    {
        var examination = Open();
        examination.ChaptersToRelearn.ShouldBeEmpty();

        Fail(examination, wrong: Q1);
        Fail(examination, wrong: Q2);
        examination.ChaptersToRelearn.ShouldBeEmpty();
        Fail(examination, wrong: Q1);

        examination.Status.ShouldBe(ExaminationStatus.Exhausted);
        examination.ChaptersToRelearn.ShouldBe([Hygiene, Gloves], ignoreOrder: true);

        (examination.Unlock(Later, Later) is Unit).ShouldBeTrue();

        examination.ChaptersToRelearn.ShouldBeEmpty();
    }

    private static Examination Open() =>
        Examination.Open(
            ExaminationIdentifier.New(),
            LearningSessionIdentifier.From(Guid.CreateVersion7()),
            PersonIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            Version,
            Now);

    private static void StartAttempt(Examination examination) =>
        (examination.StartAttempt(AttemptIdentifier.New(), [Q2, Q1], Now) is AttemptIdentifier).ShouldBeTrue();

    private static void Fail(
        Examination examination,
        QuestionVersionIdentifier wrong)
    {
        StartAttempt(examination);
        examination.Answer(Q1, wrong == Q1 ? [D] : [A], Answerables.Of(Definition), Now);
        examination.Answer(Q2, wrong == Q2 ? [D] : [B, C], Answerables.Of(Definition), Now);
        examination.Submit(Definition, Now).Value.ShouldBe(AttemptOutcome.Failed);
    }

    private static IReadOnlyList<IDomainEvent> Pending(Examination examination) => ((IEventSourced)examination).PendingEvents;

    private static AnswerOptionIdentifier NewOption() => AnswerOptionIdentifier.From(Guid.CreateVersion7());
}
