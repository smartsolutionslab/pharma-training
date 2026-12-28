using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>An examination's view follows its stream: the opening, each attempt with its questions in order, the last answer per question and the submit (#697).</summary>
public class ExaminationViewProjectionTests
{
    private static readonly Timestamp Now = Timestamp.From(AttemptFixture.Now);

    [Fact]
    public async Task An_opened_examination_is_viewed_opened_with_no_attempt()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();

        var view = ExaminationViews.Project(fixture.Stream());

        view.Id.ShouldBe(fixture.Examination.Value);
        view.Opened.ShouldBeTrue();
        view.SessionId.ShouldBe(fixture.Session.Value);
        view.LearnerId.ShouldBe(fixture.Learner.Value);
        view.CourseVersionId.ShouldBe(fixture.Version.Value);
        view.Attempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_started_attempt_is_viewed_open_with_its_questions_in_the_stored_order()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var attempt = AttemptIdentifier.New();
        await fixture.ChangeAsync(examination => examination.StartAttempt(
            attempt,
            [AttemptFixture.Q2, AttemptFixture.Q1],
            Now));

        var started = ExaminationViews.Project(fixture.Stream()).Attempts.ShouldHaveSingleItem();

        started.Id.ShouldBe(attempt.Value);
        started.Number.ShouldBe(1);
        started.QuestionIds.ShouldBe([AttemptFixture.Q2.Value, AttemptFixture.Q1.Value]);
        started.Answers.ShouldBeEmpty();
        started.Closed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_question_answered_twice_is_viewed_with_its_last_answer()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        await fixture.ChangeAsync(examination =>
        {
            examination.StartAttempt(AttemptIdentifier.New(), [AttemptFixture.Q1, AttemptFixture.Q2], Now);
            examination.Answer(AttemptFixture.Q2, [AttemptFixture.B], Answerables.Of(fixture.Definition), Now);
            examination.Answer(
                AttemptFixture.Q2,
                [AttemptFixture.B, AttemptFixture.C],
                Answerables.Of(fixture.Definition),
                Now);
        });

        var attempt = ExaminationViews.Project(fixture.Stream()).Attempts.ShouldHaveSingleItem();
        var answer = attempt.Answers.ShouldHaveSingleItem();

        answer.QuestionId.ShouldBe(AttemptFixture.Q2.Value);
        answer.OptionIds.ShouldBe([AttemptFixture.B.Value, AttemptFixture.C.Value]);
    }

    [Fact]
    public async Task A_submitted_attempt_is_viewed_closed_and_the_next_one_open()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        await fixture.AttemptThroughTheDomainAsync([AttemptFixture.D], [AttemptFixture.E]);
        await fixture.ChangeAsync(examination => examination.StartAttempt(
            AttemptIdentifier.New(),
            [AttemptFixture.Q1, AttemptFixture.Q2],
            Now));

        var attempts = ExaminationViews.Project(fixture.Stream()).Attempts;

        attempts.Select(attempt => (attempt.Number, attempt.Closed)).ShouldBe([(1, true), (2, false)]);
    }

    [Fact]
    public async Task Passing_exhausting_and_unlocking_leave_the_attempts_as_their_submits_left_them()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        await fixture.AttemptThroughTheDomainAsync([AttemptFixture.D], [AttemptFixture.E]);
        await fixture.AttemptThroughTheDomainAsync([AttemptFixture.D], [AttemptFixture.E]);
        await fixture.AttemptThroughTheDomainAsync([AttemptFixture.D], [AttemptFixture.E]);
        var completed = Timestamp.From(AttemptFixture.Now.AddDays(1));
        await fixture.ChangeAsync(examination => examination.Unlock(completed, completed));
        await fixture.AttemptThroughTheDomainAsync([AttemptFixture.A], [AttemptFixture.B, AttemptFixture.C]);
        fixture.Stream().ShouldContain(domainEvent => domainEvent is ExaminationExhausted);
        fixture.Stream().ShouldContain(domainEvent => domainEvent is ExaminationUnlocked);
        fixture.Stream().ShouldContain(domainEvent => domainEvent is ExaminationPassed);

        var attempts = ExaminationViews.Project(fixture.Stream()).Attempts;

        attempts.Select(attempt => (attempt.Number, attempt.Closed))
            .ShouldBe([(1, true), (2, true), (3, true), (1, true)]);
        attempts.ShouldAllBe(attempt => attempt.Answers.Count == 2);
    }

    /// <summary>The client sees a viewed attempt as it sees the replayed one: questions, option order (ADR 0022) and answers alike.</summary>
    [Fact]
    public async Task A_viewed_attempt_maps_to_the_same_attempt_as_the_replayed_one()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        ((await fixture.AnswerAsync(AttemptFixture.Q2, AttemptFixture.C, AttemptFixture.B)) is Unit).ShouldBeTrue();
        var examination = (await fixture.Store.LoadAsync<Examination>(
            fixture.Examination,
            AttemptFixture.Token)).ShouldNotBeNull();
        var view = ExaminationViews.Project(fixture.Stream()).ToViewedExamination().ShouldNotBeNull();
        var attempt = view.Attempts.ShouldHaveSingleItem();

        var viewed = attempt.ToAssessmentAttemptDto(fixture.Copy());

        viewed.ShouldBeEquivalentTo(examination.CurrentAttempt.ShouldNotBeNull().ToAssessmentAttemptDto(fixture.Copy()));
    }

    /// <summary>
    /// Marten gives a stream that existed before the projection a blank view at its next event. An answer or a submit
    /// of an attempt the view never saw start must not fail the append that carries it.
    /// </summary>
    [Fact]
    public void A_blank_view_takes_an_answer_and_a_submit_of_an_attempt_it_never_saw()
    {
        var examination = ExaminationIdentifier.New();
        var attempt = AttemptIdentifier.New();

        IEnumerable<BuildingBlocks.EventSourcing.IDomainEvent> events =
        [
            new QuestionAnswered(examination, attempt, AttemptFixture.Q1, [AttemptFixture.A], Now),
            new AttemptSubmitted(
                examination,
                attempt,
                ScorePercent.From(50),
                AttemptOutcome.Failed,
                [AttemptFixture.Gloves],
                Now),
        ];
        var view = ExaminationViews.ProjectOnto(new ExaminationView { Id = examination.Value }, events);

        view.Opened.ShouldBeFalse();
        view.Attempts.ShouldBeEmpty();
    }
}
