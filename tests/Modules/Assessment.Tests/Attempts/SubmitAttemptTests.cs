using System.Net;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;
using static SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts.AttemptFixture;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The learner submits their open attempt and the server scores it against the version's copy, without partial
/// credit. A pass is stored, then announced as TestPassedV1 for Learning's session; a failure as TestFailedV1, and the
/// last allowed failure also as AttemptsExhaustedV1 with every chapter failed since the last unlock. The result shows
/// the score, the outcome, the chapters to repeat and the attempts left, never which answer was right.
/// </summary>
public class SubmitAttemptTests
{
    private readonly AttemptFixture fixture = new();

    [Fact]
    public async Task All_right_passes_with_100_and_publishes_one_TestPassedV1_after_saving()
    {
        await fixture.OpenAsync();
        var started = (await fixture.StartAsync()).ShouldSucceed();
        await fixture.AnswerAsync(Q1, A);
        await fixture.AnswerAsync(Q2, C, B);
        fixture.Steps.Clear();

        var submitted = (await fixture.SubmitAsync()).ShouldSucceed();

        submitted.ShouldBe(started);
        fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestPassedV1>();
        fixture.UnitOfWork.Commits.ShouldBe(1);
        fixture.Stream()[^1].ShouldBeOfType<ExaminationPassed>();
        fixture.Steps.ShouldBe([InMemoryAssessmentAggregateStore.Saved, RecordingAssessmentUnitOfWork.Queued, InMemoryAnnouncedEvents.Marked, InMemoryAnnouncedEvents.Marked, RecordingAssessmentUnitOfWork.Committed]);

        var result = (await fixture.ResultAsync(submitted)).ShouldSucceed();
        (result.AttemptId, result.Number, result.ScorePercent, result.PassingScorePercent, result.Outcome, result.AttemptsLeft)
            .ShouldBe((started.Value, 1, 100, 80, AssessmentAttemptOutcome.Passed, 0));
        result.ChaptersToRepeat.ShouldBeEmpty();
    }

    [Fact]
    public async Task TestPassedV1_names_learnings_session_not_the_examination()
    {
        await fixture.OpenAsync();
        fixture.Time.Advance(TimeSpan.FromMinutes(20));

        var submitted = (await fixture.AttemptAsync([A], [B, C])).ShouldSucceed();

        var passed = fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestPassedV1>();
        passed.SessionId.ShouldBe(fixture.Session.Value);
        passed.SessionId.ShouldNotBe(ExaminationIdentifier.For(fixture.Session).Value);
        passed.PersonId.ShouldBe(fixture.Learner.Value);
        passed.AttemptId.ShouldBe(submitted.Value);
        passed.CourseId.ShouldBe(fixture.Course.Value);
        passed.CourseVersionId.ShouldBe(fixture.Version.Value);
        passed.ScorePercent.ShouldBe(100);
        passed.PassedAt.ShouldBe(fixture.Time.GetUtcNow());
    }

    /// <summary>The issue's reference test at the use case: two of the three options of the multiple choice question are no answer to it.</summary>
    [Fact]
    public async Task Two_of_three_right_options_score_no_partial_credit()
    {
        await fixture.OpenAsync();

        var submitted = (await fixture.AttemptAsync([A], [B])).ShouldSucceed();

        var result = (await fixture.ResultAsync(submitted)).ShouldSucceed();
        result.ScorePercent.ShouldBe(50);
        result.Outcome.ShouldBe(AssessmentAttemptOutcome.Failed);
        result.ChaptersToRepeat.ShouldBe([Gloves.Value]);
        fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestFailedV1>();
    }

    [Fact]
    public async Task An_unanswered_question_is_wrong()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        ((await fixture.AnswerAsync(Q2, B, C)) is Unit).ShouldBeTrue();

        var submitted = (await fixture.SubmitAsync()).ShouldSucceed();

        var result = (await fixture.ResultAsync(submitted)).ShouldSucceed();
        result.ScorePercent.ShouldBe(50);
        result.ChaptersToRepeat.ShouldBe([Hygiene.Value]);
    }

    [Fact]
    public async Task A_failed_attempt_publishes_one_TestFailedV1_after_saving_and_names_its_chapters_to_repeat()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        await fixture.AnswerAsync(Q1, D);
        await fixture.AnswerAsync(Q2, B, C);
        fixture.Steps.Clear();

        var submitted = (await fixture.SubmitAsync()).ShouldSucceed();

        fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestFailedV1>();
        fixture.UnitOfWork.Commits.ShouldBe(1);
        fixture.Steps.ShouldBe([InMemoryAssessmentAggregateStore.Saved, RecordingAssessmentUnitOfWork.Queued, InMemoryAnnouncedEvents.Marked, RecordingAssessmentUnitOfWork.Committed]);
        fixture.Stream()[^1].ShouldBeOfType<AttemptSubmitted>().Outcome.ShouldBe(AttemptOutcome.Failed);
        var result = (await fixture.ResultAsync(submitted)).ShouldSucceed();
        (result.Number, result.ScorePercent, result.PassingScorePercent, result.Outcome, result.AttemptsLeft)
            .ShouldBe((1, 50, 80, AssessmentAttemptOutcome.Failed, 2));
        result.ChaptersToRepeat.ShouldBe([Hygiene.Value]);
    }

    [Fact]
    public async Task The_third_failure_shows_every_chapter_failed_since_the_unlock_and_no_attempts_left()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([D], [B, C]);
        var second = (await fixture.AttemptAsync([A], [B, E])).ShouldSucceed();
        var secondResult = (await fixture.ResultAsync(second)).ShouldSucceed();
        secondResult.ChaptersToRepeat.ShouldBe([Gloves.Value]);
        secondResult.AttemptsLeft.ShouldBe(1);

        var third = (await fixture.AttemptAsync([D], [B, C])).ShouldSucceed();

        var result = (await fixture.ResultAsync(third)).ShouldSucceed();
        (result.Number, result.Outcome, result.AttemptsLeft).ShouldBe((3, AssessmentAttemptOutcome.Failed, 0));
        result.ChaptersToRepeat.ShouldBe([Hygiene.Value, Gloves.Value], ignoreOrder: true);
        (await fixture.BySessionAsync()).ShouldSucceed().Status.ShouldBe(AssessmentExaminationStatus.Exhausted);
    }

    [Fact]
    public async Task TestFailedV1_names_learnings_session_the_attempt_and_its_number()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([D], [B, C]);

        var second = (await fixture.AttemptAsync([A], [B])).ShouldSucceed();

        var failures = fixture.UnitOfWork.Published.Cast<TestFailedV1>().ToList();
        failures.Select(failure => failure.AttemptNumber).ShouldBe([1, 2]);
        var failed = failures[^1];
        failed.AttemptId.ShouldBe(second.Value);
        failed.SessionId.ShouldBe(fixture.Session.Value);
        failed.SessionId.ShouldNotBe(fixture.Examination.Value);
        failed.PersonId.ShouldBe(fixture.Learner.Value);
        failed.CourseId.ShouldBe(fixture.Course.Value);
        failed.CourseVersionId.ShouldBe(fixture.Version.Value);
    }

    [Fact]
    public async Task The_third_failure_publishes_TestFailedV1_then_AttemptsExhaustedV1_with_every_failed_chapter_once()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([A], [B, E]);
        await fixture.AttemptAsync([D], [B, C]);
        fixture.Steps.Clear();
        fixture.UnitOfWork.Published.Clear();

        var third = await fixture.AttemptAsync([D], [B]);

        (third is AttemptIdentifier).ShouldBeTrue();
        fixture.UnitOfWork.Published.Count.ShouldBe(2);
        fixture.UnitOfWork.Published[0].ShouldBeOfType<TestFailedV1>().AttemptNumber.ShouldBe(3);
        var exhausted = fixture.UnitOfWork.Published[1].ShouldBeOfType<AttemptsExhaustedV1>();
        exhausted.SessionId.ShouldBe(fixture.Session.Value);
        exhausted.PersonId.ShouldBe(fixture.Learner.Value);
        exhausted.CourseId.ShouldBe(fixture.Course.Value);
        exhausted.CourseVersionId.ShouldBe(fixture.Version.Value);
        exhausted.FailedChapterIds.ShouldBe([Gloves.Value, Hygiene.Value]);
        fixture.UnitOfWork.Commits.ShouldBe(3);
        fixture.Steps.Count(step => step == RecordingAssessmentUnitOfWork.Committed).ShouldBe(1);
        fixture.Steps[^1].ShouldBe(RecordingAssessmentUnitOfWork.Committed);
        fixture.Stream()[^1].ShouldBeOfType<ExaminationExhausted>();
    }

    [Fact]
    public async Task An_exhaustion_after_an_unlock_names_only_the_chapters_failed_since_the_unlock()
    {
        await fixture.OpenAsync();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await fixture.AttemptThroughTheDomainAsync([D], [B, C]);
        }

        var completed = Timestamp.From(Now.AddDays(1));
        await fixture.ChangeAsync(examination => examination.Unlock(completed, completed));

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await fixture.AttemptAsync([A], [E]);
        }

        fixture.UnitOfWork.Published.OfType<TestFailedV1>().Select(failure => failure.AttemptNumber).ShouldBe([1, 2, 3]);
        fixture.UnitOfWork.Published.OfType<AttemptsExhaustedV1>().ShouldHaveSingleItem().FailedChapterIds.ShouldBe([Gloves.Value]);
    }

    [Fact]
    public async Task A_last_failure_that_lost_the_race_stores_and_publishes_nothing()
    {
        await fixture.OpenAsync();
        await fixture.AttemptThroughTheDomainAsync([D], [B, C]);
        await fixture.AttemptThroughTheDomainAsync([D], [B, C]);
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        await fixture.AnswerAsync(Q1, D);
        fixture.Steps.Clear();
        fixture.Store.LoseNextCommit();

        var submitted = await fixture.SubmitAsync();

        var refusal = submitted.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.examination-changed");
        fixture.Stream().OfType<ExaminationExhausted>().ShouldBeEmpty();
        fixture.UnitOfWork.Published.ShouldBeEmpty();
        fixture.UnitOfWork.Commits.ShouldBe(0);
        fixture.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_passed_attempt_has_no_chapters_to_repeat_and_no_attempts_left()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([D], [B, C]);

        var passed = (await fixture.AttemptAsync([A], [B, C])).ShouldSucceed();

        var result = (await fixture.ResultAsync(passed)).ShouldSucceed();
        (result.Number, result.ScorePercent, result.Outcome, result.AttemptsLeft).ShouldBe((2, 100, AssessmentAttemptOutcome.Passed, 0));
        result.ChaptersToRepeat.ShouldBeEmpty();
        (await fixture.BySessionAsync()).ShouldSucceed().Status.ShouldBe(AssessmentExaminationStatus.Passed);
    }

    [Fact]
    public async Task Submitting_without_an_open_attempt_is_refused()
    {
        await fixture.OpenAsync();

        var submitted = await fixture.SubmitAsync();

        var refusal = submitted.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.no-open-attempt");
        refusal.Status.ShouldBe(HttpStatusCode.Conflict);
        fixture.Saves.ShouldBe(0);
        fixture.UnitOfWork.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_submit_that_lost_the_race_stores_and_publishes_nothing()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        await fixture.AnswerAsync(Q1, A);
        await fixture.AnswerAsync(Q2, B, C);
        fixture.Steps.Clear();
        fixture.Store.LoseNextCommit();

        var submitted = await fixture.SubmitAsync();

        var refusal = submitted.ShouldBeRefused("the lost append was answered as a success");
        refusal.Code.ShouldBe("assessment.examination-changed");
        refusal.Status.ShouldBe(HttpStatusCode.Conflict);
        fixture.Stream().OfType<AttemptSubmitted>().ShouldBeEmpty();
        fixture.Stream().OfType<ExaminationPassed>().ShouldBeEmpty();
        fixture.UnitOfWork.Published.ShouldBeEmpty();
        fixture.UnitOfWork.Commits.ShouldBe(0);
        fixture.Steps.ShouldBeEmpty();
    }

    /// <summary>
    /// The markers of what a submit announces (#277, #307) are added before the one commit that also carries the
    /// announcements, so they are stored together or not at all: one for each event the submit stores, keyed on the
    /// examination's stream and the version Marten stores the event at (the examination's version before the save plus its
    /// place among the pending events). A pass marks its AttemptSubmitted too, whose announcement is the pass's TestPassedV1,
    /// so the sweep of failures of a release before #709 never finds it.
    /// </summary>
    [Fact]
    public async Task A_passing_submit_records_its_announcement_in_the_same_commit()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        await fixture.AnswerAsync(Q1, A);
        await fixture.AnswerAsync(Q2, B, C);
        fixture.Steps.Clear();
        fixture.Time.Advance(TimeSpan.FromMinutes(20));

        var submitted = await fixture.SubmitAsync();

        (submitted is AttemptIdentifier).ShouldBeTrue();
        fixture.Announced.Added.Select(marker => (marker.StreamId.Value, marker.StreamVersion.Value, marker.AnnouncedAt.Value))
            .ShouldBe([
                (fixture.Examination.Value, VersionOf<AttemptSubmitted>(), fixture.Time.GetUtcNow()),
                (fixture.Examination.Value, VersionOf<ExaminationPassed>(), fixture.Time.GetUtcNow()),
            ]);
        fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestPassedV1>();
        fixture.Steps.LastIndexOf(InMemoryAnnouncedEvents.Marked).ShouldBeLessThan(fixture.Steps.IndexOf(RecordingAssessmentUnitOfWork.Committed));
        fixture.Steps.Count(step => step == RecordingAssessmentUnitOfWork.Committed).ShouldBe(1);
    }

    [Fact]
    public async Task A_failing_submit_records_the_announcement_of_its_failure_in_the_same_commit()
    {
        await fixture.OpenAsync();
        fixture.Steps.Clear();

        var submitted = await fixture.AttemptAsync([D], [B, C]);

        (submitted is AttemptIdentifier).ShouldBeTrue();
        fixture.Stream()[^1].ShouldBeOfType<AttemptSubmitted>().Outcome.ShouldBe(AttemptOutcome.Failed);
        var marker = fixture.Announced.Added.ShouldHaveSingleItem();
        (marker.StreamId.Value, marker.StreamVersion.Value, marker.AnnouncedAt.Value).ShouldBe((fixture.Examination.Value, (long)fixture.Stream().Count, fixture.Time.GetUtcNow()));
        fixture.UnitOfWork.Published.ShouldHaveSingleItem().ShouldBeOfType<TestFailedV1>();
        fixture.Steps.LastIndexOf(InMemoryAnnouncedEvents.Marked).ShouldBeLessThan(fixture.Steps.LastIndexOf(RecordingAssessmentUnitOfWork.Committed));
    }

    [Fact]
    public async Task The_third_failure_records_the_announcements_of_the_failure_and_the_lock_in_the_same_commit()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([A], [B, E]);
        await fixture.AttemptAsync([D], [B, C]);
        fixture.Steps.Clear();
        fixture.Announced.Added.Clear();

        var third = await fixture.AttemptAsync([D], [B]);

        (third is AttemptIdentifier).ShouldBeTrue();
        var stream = fixture.Stream();
        fixture.Announced.Added.Select(marker => (marker.StreamId.Value, marker.StreamVersion.Value))
            .ShouldBe([(fixture.Examination.Value, stream.Count - 1L), (fixture.Examination.Value, (long)stream.Count)]);
        stream[^2].ShouldBeOfType<AttemptSubmitted>().Outcome.ShouldBe(AttemptOutcome.Failed);
        stream[^1].ShouldBeOfType<ExaminationExhausted>();
        var committed = fixture.Steps.LastIndexOf(RecordingAssessmentUnitOfWork.Committed);
        fixture.Steps.LastIndexOf(InMemoryAnnouncedEvents.Marked).ShouldBeLessThan(committed);
        fixture.Steps.Count(step => step == RecordingAssessmentUnitOfWork.Committed).ShouldBe(1);
    }

    [Fact]
    public async Task A_submit_that_lost_the_race_records_no_announcement()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        await fixture.AnswerAsync(Q1, A);
        await fixture.AnswerAsync(Q2, B, C);
        fixture.Steps.Clear();
        fixture.Store.LoseNextCommit();

        var submitted = await fixture.SubmitAsync();

        var refusal = submitted.ShouldBeRefused("the lost append was answered as a success");
        refusal.Code.ShouldBe("assessment.examination-changed");
        fixture.Announced.Added.ShouldBeEmpty();
        fixture.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_persons_examination_is_not_found()
    {
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        fixture.Steps.Clear();

        var submitted = await fixture.SubmitAsync(by: PersonIdentifier.From(Guid.CreateVersion7()));

        var refusal = submitted.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.examination-not-found");
        refusal.Status.ShouldBe(HttpStatusCode.NotFound);
        fixture.Saves.ShouldBe(0);
        fixture.UnitOfWork.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_persons_result_is_not_found()
    {
        await fixture.OpenAsync();
        var submitted = (await fixture.AttemptAsync([A], [B, C])).ShouldSucceed();

        var result = await fixture.ResultAsync(submitted, by: Guid.CreateVersion7());

        var refusal = result.ShouldBeRefused();
        refusal.Code.ShouldBe("assessment.examination-not-found");
        refusal.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>The version of the stream's one event of <typeparamref name="TEvent"/>, counted from 1, as Marten stores it.</summary>
    private long VersionOf<TEvent>()
        where TEvent : class => fixture.Stream().ToList().FindIndex(stored => stored is TEvent) + 1L;
}
