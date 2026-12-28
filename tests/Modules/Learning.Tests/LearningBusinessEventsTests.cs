using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReportProgress;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.StartLearningSession;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests;

/// <summary>
/// What Learning's log tells an operator afterwards: a session started, its content was completed, its test passed, its
/// chapters reopened. Each is one entry at Information, with ids and counts only and never the learner's id, written once
/// its commit is done; a resume, a dropped duplicate, a refusal and a lost race write none.
/// </summary>
public class LearningBusinessEventsTests
{
    private readonly OutcomeSessions sessions = new();
    private readonly InMemoryMembershipCopies memberships = new();
    private readonly InMemoryCourseVersionCopies copies = new();
    private readonly InMemoryAnnouncedEvents announced;
    private readonly FakeLogCollector log = new();

    public LearningBusinessEventsTests()
    {
        announced = new InMemoryAnnouncedEvents(sessions.Store);
        memberships.Hold(MembershipCopyRows.Started(sessions.Learner));
        copies.Hold(CourseVersionCopies.Of(
            sessions.Version.Value,
            (sessions.Intro.Value, 1, ChapterKind.Text),
            (sessions.Handbook.Value, 2, ChapterKind.Pdf)));
    }

    [Fact]
    public async Task A_started_session_is_logged_and_its_resume_is_not()
    {
        var started = (await StartAsync()).Value.ShouldBeOfType<LearningSessionStart>();
        (await StartAsync()).Value.ShouldBeOfType<LearningSessionStart>().Outcome.ShouldBe(SessionStartOutcome.Resumed);

        var entry = OnlyEntry("Learning session {Session} is started on course version {CourseVersion}.");
        entry.GetStructuredStateValue("Session").ShouldBe(started.Id.Value.ToString());
        entry.GetStructuredStateValue("CourseVersion").ShouldBe(sessions.Version.Value.ToString());
    }

    [Fact]
    public async Task Completed_content_is_logged_once_and_other_progress_is_not()
    {
        var session = (await StartAsync()).Value.ShouldBeOfType<LearningSessionStart>().Id;
        log.Clear();

        await ReportAsync(session, sessions.Intro);
        log.GetSnapshot().ShouldBeEmpty();
        await ReportAsync(session, sessions.Handbook);
        await ReportAsync(session, sessions.Handbook);

        OnlyEntry("The content of learning session {Session} is completed.")
            .GetStructuredStateValue("Session").ShouldBe(session.Value.ToString());
    }

    [Fact]
    public async Task Completed_content_that_lost_the_race_is_not_logged()
    {
        var session = (await StartAsync()).Value.ShouldBeOfType<LearningSessionStart>().Id;
        await ReportAsync(session, sessions.Intro);
        log.Clear();
        sessions.Store.LoseNextCommit();

        (await ReportAsync(session, sessions.Handbook) is ApiError).ShouldBeTrue();

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_whose_test_is_passed_is_logged_as_finished_once()
    {
        var session = await sessions.CompletedAsync();

        await PassAsync(session);
        await PassAsync(session);

        OnlyEntry("Learning session {Session} is finished: its test is passed.")
            .GetStructuredStateValue("Session").ShouldBe(session.Value.ToString());
    }

    [Fact]
    public async Task Reopened_chapters_are_logged_once_with_their_number()
    {
        var session = await sessions.CompletedAsync();
        var exhausted = sessions.Exhausted(session, sessions.Intro, sessions.Handbook);

        await ExhaustAsync(exhausted);
        await ExhaustAsync(OutcomeSessions.Redelivered(exhausted));

        var entry = OnlyEntry(
            "{Chapters} chapters of learning session {Session} are reopened: the attempts at its test are exhausted.");
        entry.GetStructuredStateValue("Session").ShouldBe(session.Value.ToString());
        entry.GetStructuredStateValue("Chapters").ShouldBe("2");
    }

    [Fact]
    public async Task An_exhaustion_that_reopens_nothing_is_not_logged()
    {
        var session = await sessions.StartedAsync();

        await ExhaustAsync(sessions.Exhausted(session, sessions.Handbook));

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_the_learners_id()
    {
        var session = (await StartAsync()).Value.ShouldBeOfType<LearningSessionStart>().Id;
        await ReportAsync(session, sessions.Intro);
        await ReportAsync(session, sessions.Handbook);
        var course = (await sessions.LoadAsync(session)).Course.Value;
        await ExhaustAsync(sessions.Exhausted(session, sessions.Handbook) with { CourseId = course });
        await PassAsync(session);

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(4);
        foreach (var entry in entries)
        {
            entry.Message.ShouldNotContain(sessions.Learner.Value.ToString());
            entry.StructuredState.ShouldNotBeNull().ShouldAllBe(
                value => value.Value != sessions.Learner.Value.ToString());
        }
    }

    private Task<Result<LearningSessionStart>> StartAsync() =>
        new StartLearningSessionHandler(
            copies,
            memberships,
            sessions.Store,
            sessions.Store,
            sessions.Store,
            announced,
            sessions.Time,
            new FakeLogger<StartLearningSessionHandler>(log)).HandleAsync(
            new StartLearningSession(sessions.Learner, sessions.Version),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> ReportAsync(
        LearningSessionIdentifier session,
        ChapterIdentifier chapter) =>
        new ReportProgressHandler(
            memberships,
            sessions.Store,
            sessions.Store,
            announced,
            copies,
            sessions.Time,
            new FakeLogger<ReportProgressHandler>(log)).HandleAsync(
            new ReportProgress(session, sessions.Learner, chapter, ProgressPercent.Complete),
            TestContext.Current.CancellationToken);

    private async Task PassAsync(LearningSessionIdentifier session)
    {
        var passed = sessions.Passed(session) with { CourseId = (await sessions.LoadAsync(session)).Course.Value };
        await new TestPassedV1Consumer(
            sessions.Store,
            sessions.Store,
            new FakeLogger<TestPassedV1Consumer>(log)).HandleAsync(passed, TestContext.Current.CancellationToken);
    }

    private Task ExhaustAsync(AttemptsExhaustedV1 exhausted) =>
        new AttemptsExhaustedV1Consumer(
            sessions.Store,
            sessions.Store,
            sessions.Time,
            new FakeLogger<AttemptsExhaustedV1Consumer>(log)).HandleAsync(
            exhausted,
            TestContext.Current.CancellationToken);

    private FakeLogRecord OnlyEntry(string template)
    {
        var entry = log.GetSnapshot().ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        return entry;
    }
}
