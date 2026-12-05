namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// <c>DemoSeeder:CatalogCourses</c> (#595), a setting for tests alone: with it a run seeds every course without a topic and
/// the first n catalog courses, and says so. It is accepted only with the target Local and as a whole number of at least 1;
/// otherwise the settings are refused with exit code 2 before any call, naming the key and never its value. Without it
/// every catalog course is seeded.
/// </summary>
public class CatalogLimitTests
{
    private const string Key = "DemoSeeder:CatalogCourses";

    [Fact]
    public async Task A_catalog_limit_seeds_every_course_without_a_topic_and_the_first_catalog_courses_alone()
    {
        var harness = Served(new SeederHarness());

        var exitCode = await harness.RunAsync(Plans.WithCatalog(3), LocalSettings.Build(values => values[Key] = "2"));

        exitCode.ShouldBe(
            0,
            $"The run failed. Output:\n{harness.Output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.Api.Versions.Select(version => version.Title)
            .ShouldBe(
                [Plans.Course, Plans.CatalogCourse(1), Plans.CatalogCourse(2)],
                ignoreOrder: true,
                "The course without a topic and the first two catalog courses alone.");
        harness.Output.ToString().ShouldContain(
            "Demo data: seeding 2 of the 3 catalog courses (DemoSeeder:CatalogCourses).",
            Case.Sensitive);
    }

    [Fact]
    public async Task A_second_run_with_the_same_limit_creates_nothing()
    {
        var harness = Served(new SeederHarness());
        var settings = LocalSettings.Build(values => values[Key] = "2");
        (await harness.RunAsync(
            Plans.WithCatalog(3),
            settings)).ShouldBe(
            0,
            $"The first run failed. Output:\n{harness.Output}");
        harness.App.Api.Versions.Select(version => version.Title)
            .ShouldBe(
                [Plans.Course, Plans.CatalogCourse(1), Plans.CatalogCourse(2)],
                ignoreOrder: true,
                "The first run seeds the first two catalog courses alone.");
        var changes = harness.App.Api.Changes;
        harness.App.Forget();
        harness.Output.GetStringBuilder().Clear();

        var exitCode = await harness.RunAsync(Plans.WithCatalog(3), settings);

        exitCode.ShouldBe(0, $"The second run failed. Output:\n{harness.Output}");
        harness.App.EdgeRequests.Where(request => request.IsWrite).Select(request => request.ToString())
            .ShouldBeEmpty("A second run with the same limit issues only GETs to the edge.");
        harness.App.Api.Changes.ShouldBe(changes, "The edge stored nothing on the second run.");
        harness.Output.ToString().ShouldContain("Demo data: 0 created");
    }

    [Theory]
    [InlineData("1")]
    [InlineData("3")]
    [InlineData("many")]
    public async Task A_catalog_limit_is_refused_with_the_target_Staging(string limit)
    {
        var harness = Served(StagingSettings.Harness());
        harness.App.Mail.RequiredAuth = StagingSettings.MailpitAuth;
        harness.App.Storage.Origin = new Uri("https://storage.staging.example.com");

        var exitCode = await harness.RunAsync(
            Plans.WithCatalog(3),
            StagingSettings.Build(values => values[Key] = limit));

        Refused(harness, exitCode, null);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+2")]
    [InlineData("1.5")]
    [InlineData("three")]
    public async Task A_catalog_limit_that_is_not_a_whole_number_of_at_least_1_is_refused(string limit)
    {
        var harness = Served(new SeederHarness());

        var exitCode = await harness.RunAsync(Plans.WithCatalog(3), LocalSettings.Build(values => values[Key] = limit));

        Refused(harness, exitCode, limit);
    }

    [Fact]
    public async Task Without_a_catalog_limit_every_catalog_course_is_seeded()
    {
        var harness = Served(new SeederHarness());

        var exitCode = await harness.RunAsync(Plans.WithCatalog(3));

        exitCode.ShouldBe(
            0,
            $"The run failed. Output:\n{harness.Output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.Api.Versions.Select(version => version.Title)
            .ShouldBe(
                [Plans.Course, Plans.CatalogCourse(1), Plans.CatalogCourse(2), Plans.CatalogCourse(3)],
                ignoreOrder: true,
                "Without the setting the whole catalog is seeded.");
        harness.Output.ToString().ShouldNotContain("catalog courses (DemoSeeder:CatalogCourses)", Case.Sensitive);
    }

    private static SeederHarness Served(SeederHarness harness)
    {
        Plans.ServeMedia(harness.App);
        return harness;
    }

    /// <summary>
    /// Exit code 2 before any call, the key named; with <paramref name="value"/>, the refusal's own line does not name it
    /// (the rest of the output is not searched, where a digit such as 0 may stand for something else).
    /// </summary>
    private static void Refused(
        SeederHarness harness,
        int exitCode,
        string? value)
    {
        var output = harness.Output.ToString();
        exitCode.ShouldBe(
            2,
            $"{Key} should be refused. Output:\n{output}\nRequests:\n{string.Join('\n', harness.App.Requests)}");
        harness.App.Requests.ShouldBeEmpty("Refused settings make no call at all.");
        output.ShouldContain(Key, Case.Sensitive, "The refusal names the key.");
        if (value is not null)
        {
            var refusal = output.Split('\n').First(line => line.Contains(Key, StringComparison.Ordinal));
            refusal[(refusal.IndexOf(Key, StringComparison.Ordinal) + Key.Length)..]
                .ShouldNotContain(value, Case.Sensitive, "The refusal names the key, never its value.");
        }
    }
}
