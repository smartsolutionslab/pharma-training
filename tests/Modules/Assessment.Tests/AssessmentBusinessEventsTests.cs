using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;
using static SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts.AttemptFixture;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests;

/// <summary>
/// What Assessment's log tells an operator afterwards: an attempt started, an attempt submitted and how it ended. Each
/// is one entry at Information, never with the learner's id, written once its commit is done; a refusal and a lost race
/// write none.
/// </summary>
public class AssessmentBusinessEventsTests
{
    private const string Started = "Attempt {Attempt} at examination {Examination} is started.";
    private const string Submitted =
        "Attempt {Attempt} at examination {Examination} is submitted: {Outcome}; attempts exhausted: {Exhausted}.";

    private readonly AttemptFixture fixture = new();

    [Fact]
    public async Task A_started_attempt_is_logged_and_a_refused_start_is_not()
    {
        await fixture.OpenAsync();

        var attempt = (await fixture.StartAsync()).ShouldSucceed();
        (await fixture.StartAsync()).ShouldBeRefused();

        ShouldTell(fixture.Log.GetSnapshot().ShouldHaveSingleItem(), Started, attempt);
    }

    [Fact]
    public async Task A_passed_attempt_is_logged_with_its_outcome()
    {
        await fixture.OpenAsync();

        var attempt = (await fixture.AttemptAsync([A], [B, C])).ShouldSucceed();
        (await fixture.SubmitAsync()).ShouldBeRefused();

        ShouldTellSubmitted(attempt, AttemptOutcome.Passed, exhausted: false);
    }

    [Fact]
    public async Task A_failed_attempt_is_logged_as_exhausting_only_when_it_was_the_last_allowed()
    {
        await fixture.OpenAsync();

        var first = (await fixture.AttemptAsync([D], [B, C])).ShouldSucceed();
        ShouldTellSubmitted(first, AttemptOutcome.Failed, exhausted: false);
        await fixture.AttemptAsync([D], [B, C]);
        fixture.Log.Clear();
        var last = (await fixture.AttemptAsync([D], [B, C])).ShouldSucceed();

        ShouldTellSubmitted(last, AttemptOutcome.Failed, exhausted: true);
    }

    [Fact]
    public async Task A_start_and_a_submit_that_lost_the_race_are_not_logged()
    {
        await fixture.OpenAsync();
        fixture.Store.LoseNextCommit();
        (await fixture.StartAsync()).ShouldBeRefused().Code.ShouldBe("assessment.examination-changed");
        fixture.Log.GetSnapshot().ShouldBeEmpty();

        (await fixture.StartAsync()).ShouldSucceed();
        (await fixture.AnswerAsync(Q1, A)).ShouldSucceed();
        (await fixture.AnswerAsync(Q2, B, C)).ShouldSucceed();
        fixture.Log.Clear();
        fixture.Store.LoseNextCommit();
        (await fixture.SubmitAsync()).ShouldBeRefused().Code.ShouldBe("assessment.examination-changed");

        fixture.Log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_the_learners_id()
    {
        await fixture.OpenAsync();
        await fixture.AttemptAsync([A], [B, C]);

        var entries = fixture.Log.GetSnapshot();
        entries.Count.ShouldBe(2);
        foreach (var entry in entries)
        {
            entry.Message.ShouldNotContain(fixture.Learner.Value.ToString());
            entry.StructuredState.ShouldNotBeNull().ShouldAllBe(
                value => value.Value != fixture.Learner.Value.ToString());
        }
    }

    private void ShouldTellSubmitted(
        AttemptIdentifier attempt,
        AttemptOutcome outcome,
        bool exhausted)
    {
        var entry = fixture.Log.GetSnapshot()
            .Where(record => record.GetStructuredStateValue("{OriginalFormat}") == Submitted)
            .ShouldHaveSingleItem();
        ShouldTell(entry, Submitted, attempt);
        entry.GetStructuredStateValue("Outcome").ShouldBe(outcome.ToString());
        entry.GetStructuredStateValue("Exhausted").ShouldBe(exhausted.ToString());
    }

    private void ShouldTell(
        FakeLogRecord entry,
        string template,
        AttemptIdentifier attempt)
    {
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        entry.GetStructuredStateValue("Attempt").ShouldBe(attempt.Value.ToString());
        entry.GetStructuredStateValue("Examination").ShouldBe(fixture.Examination.Value.ToString());
    }
}
