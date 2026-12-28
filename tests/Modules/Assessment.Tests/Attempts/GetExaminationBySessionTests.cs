using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using static SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts.AttemptFixture;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The learner's client knows its learning session and reads the examination by it, with the id the attempt routes
/// need. Examination ids are derivable, so another person's examination is not found, exactly like an unknown one.
/// </summary>
public class GetExaminationBySessionTests
{
    private readonly AttemptFixture fixture = new();

    [Fact]
    public async Task The_learners_examination_is_found_by_its_session_with_its_id_status_and_attempts()
    {
        await fixture.OpenAsync();

        var read = (await fixture.BySessionAsync()).ShouldSucceed();

        var expected = new AssessmentExaminationDto(
            ExaminationIdentifier.For(fixture.Session).Value,
            fixture.Session.Value,
            fixture.Course.Value,
            fixture.Version.Value,
            AssessmentExaminationStatus.Unlocked,
            AttemptsUsed: 0,
            MaxAttempts: 3,
            CurrentAttempt: null,
            LastResult: null);
        read.ShouldBe(expected);
    }

    [Fact]
    public async Task Another_persons_examination_is_not_found()
    {
        await fixture.OpenAsync();

        var read = await fixture.BySessionAsync(by: Guid.CreateVersion7());

        var refusal = read.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.examination-not-found");
        refusal.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>The empty Guid is no session at all: it does not bind, and the route answers 400 (the integration tests).</summary>
    [Fact]
    public async Task An_unknown_session_is_not_found()
    {
        await fixture.OpenAsync();

        var read = await fixture.BySessionAsync(session: Guid.CreateVersion7());

        var refusal = read.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.examination-not-found");
        refusal.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Before_the_definition_arrives_max_attempts_is_null()
    {
        await fixture.OpenAsync(withDefinition: false);

        var read = (await fixture.BySessionAsync()).ShouldSucceed();

        read.Status.ShouldBe(AssessmentExaminationStatus.Unlocked);
        read.MaxAttempts.ShouldBeNull();
        read.AttemptsUsed.ShouldBe(0);
    }

    [Fact]
    public async Task An_open_attempt_is_shown_as_current_and_counts_as_used()
    {
        await fixture.OpenAsync();
        var started = (await fixture.StartAsync()).ShouldSucceed();
        ((await fixture.AnswerAsync(Q2, C, B)) is Unit).ShouldBeTrue();

        var read = (await fixture.BySessionAsync()).ShouldSucceed();

        read.Status.ShouldBe(AssessmentExaminationStatus.InAttempt);
        read.AttemptsUsed.ShouldBe(1);
        read.LastResult.ShouldBeNull();
        var current = read.CurrentAttempt.ShouldNotBeNull();
        current.Id.ShouldBe(started.Value);
        current.Number.ShouldBe(1);
        current.Questions.Select(question => question.Id).ShouldBe(AttemptShuffle.Questions(
            started,
            [Q1, Q2]).Select(question => question.Value));
        current.Questions.Single(question => question.Id == Q2.Value).ChosenOptionIds.ShouldBe(
            [C.Value, B.Value],
            ignoreOrder: true);
        current.Questions.Single(question => question.Id == Q1.Value).ChosenOptionIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task After_a_failed_attempt_the_last_result_is_shown_and_no_current_attempt()
    {
        await fixture.OpenAsync();
        var submitted = (await fixture.AttemptAsync([D], [B, C])).ShouldSucceed();

        var read = (await fixture.BySessionAsync()).ShouldSucceed();

        read.Status.ShouldBe(AssessmentExaminationStatus.Unlocked);
        read.AttemptsUsed.ShouldBe(1);
        read.MaxAttempts.ShouldBe(3);
        read.CurrentAttempt.ShouldBeNull();
        var last = read.LastResult.ShouldNotBeNull();
        (last.AttemptId, last.Number, last.ScorePercent, last.PassingScorePercent, last.Outcome, last.AttemptsLeft)
            .ShouldBe((submitted.Value, 1, 50, 80, AssessmentAttemptOutcome.Failed, 2));
        last.ChaptersToRepeat.ShouldBe([Hygiene.Value]);
    }
}
