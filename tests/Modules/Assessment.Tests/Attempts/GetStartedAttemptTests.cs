using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The start answers its attempt from the examination's view, without replaying the stream; an examination whose
/// stream existed before the view is answered from one replay instead (#697, ADR 0064).
/// </summary>
public class GetStartedAttemptTests
{
    [Fact]
    public async Task A_started_attempt_is_answered_from_the_view_without_a_replay()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var attempt = (await fixture.StartAsync()).Value;
        var loads = fixture.Store.Loads;

        var started = Succeeded(await fixture.StartedAttemptAsync(attempt));

        fixture.Store.Loads.ShouldBe(loads);
        ShouldBeTheStreams(started, fixture, attempt, number: 1);
    }

    [Fact]
    public async Task An_attempt_submitted_since_its_start_is_still_answered()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var attempt = (await fixture.StartAsync()).Value;
        ((await fixture.AnswerAsync(AttemptFixture.Q1, AttemptFixture.A)) is Unit).ShouldBeTrue();
        ((await fixture.SubmitAsync()) is AttemptId).ShouldBeTrue();

        var started = Succeeded(await fixture.StartedAttemptAsync(attempt));

        ShouldBeTheStreams(started, fixture, attempt, number: 1);
        started.Attempt.Questions.Single(question => question.Id == AttemptFixture.Q1.Value).ChosenOptionIds
            .ShouldBe([AttemptFixture.A.Value]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_persons_examination_is_not_found(bool olderThanTheView)
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var attempt = (await fixture.StartAsync()).Value;
        if (olderThanTheView)
        {
            fixture.Views.Forget(fixture.Examination);
        }

        var result = await fixture.StartedAttemptAsync(attempt, by: Guid.CreateVersion7());

        (result is ApiError).ShouldBeTrue();
        result.Error.Code.ShouldBe("assessment.examination-not-found");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_attempt_the_examination_never_started_is_not_found(bool olderThanTheView)
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptId).ShouldBeTrue();
        if (olderThanTheView)
        {
            fixture.Views.Forget(fixture.Examination);
        }

        var result = await fixture.StartedAttemptAsync(AttemptId.New());

        (result is ApiError).ShouldBeTrue();
        result.Error.Code.ShouldBe("assessment.examination-not-found");
    }

    [Fact]
    public async Task An_examination_with_no_stream_is_not_found()
    {
        var fixture = new AttemptFixture();

        var result = await fixture.StartedAttemptAsync(AttemptId.New());

        (result is ApiError).ShouldBeTrue();
        result.Error.Code.ShouldBe("assessment.examination-not-found");
    }

    [Fact]
    public async Task An_attempt_started_before_the_view_existed_is_answered_from_one_replay()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        var attempt = (await fixture.StartAsync()).Value;
        fixture.Views.Forget(fixture.Examination);
        var loads = fixture.Store.Loads;

        var started = Succeeded(await fixture.StartedAttemptAsync(attempt));

        (fixture.Store.Loads - loads).ShouldBe(1);
        ShouldBeTheStreams(started, fixture, attempt, number: 1);
    }

    /// <summary>The view of an examination older than it holds only what came after: the submit of an attempt it never saw start, then the next start.</summary>
    [Fact]
    public async Task The_next_start_on_an_examination_older_than_its_view_is_answered_from_one_replay()
    {
        var fixture = new AttemptFixture();
        await fixture.OpenAsync();
        ((await fixture.StartAsync()) is AttemptId).ShouldBeTrue();
        fixture.Views.Forget(fixture.Examination);
        ((await fixture.SubmitAsync()) is AttemptId).ShouldBeTrue();
        var attempt = (await fixture.StartAsync()).Value;
        var loads = fixture.Store.Loads;

        var started = Succeeded(await fixture.StartedAttemptAsync(attempt));

        (fixture.Store.Loads - loads).ShouldBe(1);
        ShouldBeTheStreams(started, fixture, attempt, number: 2);
    }

    private static AssessmentStartedAttemptDto Succeeded(Result<AssessmentStartedAttemptDto, ApiError> result)
    {
        (result is AssessmentStartedAttemptDto).ShouldBeTrue(result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private static void ShouldBeTheStreams(
        AssessmentStartedAttemptDto started,
        AttemptFixture fixture,
        AttemptId attempt,
        int number)
    {
        var stored = fixture.Stream().OfType<AttemptStarted>().Single(candidate => candidate.Attempt == attempt);
        started.SessionId.ShouldBe(fixture.Session.Value);
        started.Attempt.Id.ShouldBe(attempt.Value);
        started.Attempt.Number.ShouldBe(number);
        started.Attempt.Questions.Select(question => question.Id).ShouldBe(stored.Questions.Select(question => question.Value));
    }
}
