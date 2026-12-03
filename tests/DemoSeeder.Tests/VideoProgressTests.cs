using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// A learner watches a video chapter at playback pace (#505, docs/adr/0024 and 0056): its progress is reported at 100 only
/// once the chapter's full declared duration has passed on the seeder's <see cref="TimeProvider"/> since the session's
/// last answered start or progress, so Learning's 0.8 of it is met with a margin. Text chapters are reported at once.
/// <c>learning.progress-too-fast</c> is no code the seeder polls on: a refusal stops the run, and nothing is sent again.
/// The plan's video chapter lasts 20 seconds and sits between two text chapters.
/// </summary>
public class VideoProgressTests
{
    private const string Sessions = "/learning/sessions";

    private const string Progress = "/learning/sessions/{id}/progress";

    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(20);

    /// <summary>Less than the video's duration: the most a report may lag behind the answer before it, with no wait.</summary>
    private static readonly TimeSpan NoWait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_passed_learner_reports_a_video_chapter_only_after_its_duration_has_passed()
    {
        var harness = Harness();
        var learner = Plans.Employees[0];

        await harness.SeedAsync(Plans.WithMedia(Plans.VideoScenario(learner, DemoOutcome.Passed)));

        var learning = Learning(harness, learner);
        var video = ReportOn(harness, learning, Plans.VideoChapter);
        learning[video].Status.ShouldBe(200, "Learning accepted the video's progress.");
        var before = learning[..video].Last(request => request.Status < 400);
        (learning[video].At - before.At).ShouldBeGreaterThanOrEqualTo(
            Duration,
            $"The video's 100 is reported {Duration} after the answer before it ({before}), not sooner.");
        harness.App.Api.ProgressTooFast.ShouldBe(0, "No progress report was refused as too fast.");
        harness.App.Api.Certificates.ShouldBe([(learner, Plans.VideoCourse)]);
    }

    [Fact]
    public async Task The_wait_runs_from_the_last_answered_progress_not_from_the_session_start()
    {
        var harness = Harness();
        var learner = Plans.Employees[0];
        // Learning takes a minute to answer the text chapter's progress: longer than the video, so a wait counted from the
        // session's start would be over before the text's answer arrives.
        harness.App.Api.TextProgressTakes = TimeSpan.FromMinutes(1);

        await harness.SeedAsync(Plans.WithMedia(Plans.VideoScenario(learner, DemoOutcome.Passed)));

        var learning = Learning(harness, learner);
        var text = ReportOn(harness, learning, "Kapitel 1");
        var video = ReportOn(harness, learning, Plans.VideoChapter);
        video.ShouldBeGreaterThan(text);
        (learning[video].At - learning[text].At).ShouldBeGreaterThanOrEqualTo(
            Duration,
            "The wait starts when the text chapter's progress is answered.");
        harness.App.Api.ProgressTooFast.ShouldBe(0);
    }

    [Fact]
    public async Task Text_chapters_are_reported_without_waiting()
    {
        var harness = Harness();
        var learner = Plans.Employees[0];

        await harness.SeedAsync(Plans.WithMedia(Plans.VideoScenario(learner, DemoOutcome.Passed)));

        var learning = Learning(harness, learner);
        var start = learning.FindIndex(request => request.Route == Sessions);
        var first = ReportOn(harness, learning, "Kapitel 1");
        var video = ReportOn(harness, learning, Plans.VideoChapter);
        var last = ReportOn(harness, learning, "Kapitel 3");
        (learning[first].At - learning[start].At).ShouldBeLessThan(
            NoWait,
            "The first text chapter is reported as soon as the session starts.");
        (learning[last].At - learning[video].At).ShouldBeLessThan(
            NoWait,
            "The text chapter after the video is reported as soon as the video's progress is answered.");
    }

    [Fact]
    public async Task A_started_learner_on_a_course_whose_first_chapter_is_text_never_waits()
    {
        var harness = Harness();
        var learner = Plans.Employees[3];

        var exitCode = await harness.RunOnAStoppedClockAsync(
            Plans.WithMedia(Plans.VideoScenario(learner, DemoOutcome.Started)),
            TimeSpan.FromSeconds(30));

        exitCode.ShouldBe(0, $"The run failed. Output:\n{harness.Output}");
        var learning = Learning(harness, learner);
        learning.Where(request => request.Route == Progress).ShouldHaveSingleItem("Started completes the first chapter only.");
        ReportOn(harness, learning, "Kapitel 1").ShouldBeGreaterThan(0);
        harness.App.Api.CompletedChapters(learner, Plans.VideoCourse).ShouldBe(["Kapitel 1"]);
    }

    [Fact]
    public async Task A_progress_too_fast_refusal_stops_the_run()
    {
        var harness = Harness();
        var learner = Plans.Employees[0];
        harness.App.Api.RefuseVideoProgress = true;

        var exitCode = await harness.RunAsync(Plans.WithMedia(Plans.VideoScenario(learner, DemoOutcome.Passed)));

        var output = harness.Output.ToString();
        exitCode.ShouldBe(1, $"A refusal the seeder does not poll on stops the run. Output:\n{output}");
        output.ShouldContain("learning.progress-too-fast", Case.Sensitive, "The failure names the code.");
        var learning = Learning(harness, learner);
        learning.Count(request => request.Route == Progress && request.Status == 422).ShouldBe(
            1,
            "A refused progress report is never sent again.");
        harness.App.Api.ProgressTooFast.ShouldBe(1);
        harness.App.Api.Certificates.ShouldBeEmpty();
    }

    private static SeederHarness Harness()
    {
        var harness = new SeederHarness();
        Plans.ServeMedia(harness.App);
        return harness;
    }

    /// <summary>The learner's session starts and progress reports, in order.</summary>
    private static List<RecordedRequest> Learning(
        SeederHarness harness,
        string learner) =>
        [.. harness.App.EdgeRequests.Where(request => request.User == learner && request.Method == "POST" && request.Route is Sessions or Progress)];

    /// <summary>The index in <paramref name="learning"/> of the one progress report on the chapter with the title.</summary>
    private static int ReportOn(
        SeederHarness harness,
        List<RecordedRequest> learning,
        string chapter)
    {
        var chapters = harness.App.Api.ChaptersOf(Plans.VideoCourse, 1);
        chapters.Single(each => each.Title == Plans.VideoChapter).Kind.ShouldBe(
            "Video",
            "The course's second chapter is a video chapter.");
        var id = chapters.Single(each => each.Title == chapter).Id;
        var reports = learning.Select((request, index) => (request, index))
            .Where(each => each.request.Route == Progress && JsonNode.Parse(each.request.Body)?["chapterId"]?.GetValue<string>() == id)
            .ToList();
        reports.Count.ShouldBe(1, $"{chapter} should be reported once:\n{string.Join('\n', learning)}");
        return reports[0].index;
    }
}
