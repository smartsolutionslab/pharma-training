using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// The catalog's text content (#505, <c>src/DemoSeeder/demo-catalog.json</c>): besides the four courses of #457 and the
/// second Hygiene version, at least 100 catalog courses on pharmacy-staff topics, each within Editorial's limits so every
/// one can be drafted, submitted and published: a unique <c>Demo: </c> title, a German plain-text description, three or
/// four chapters starting with a text chapter, two to four single-choice questions on text chapters, and a blueprint that
/// asks every question. Each catalog course names its topic group (<see cref="DemoCourse.Topic"/>, never sent to the API).
/// </summary>
public class CatalogPlanTests
{
    private const int TitleLimit = 150;

    private const int DescriptionLimit = 500;

    private const int QuestionLimit = 1000;

    private const int OptionLimit = 400;

    private static readonly string[] TheFour =
    [
        "Demo: Hygiene in der Apotheke",
        "Demo: BtM-Dokumentation",
        "Demo: Datenschutz (DSGVO) im Apothekenalltag",
        "Demo: Erste Hilfe / Notfallmanagement",
    ];

    private static readonly string[] MarkdownMarkers = ["#", "*", "[", "](", "`"];

    [Fact]
    public void The_plan_has_at_least_100_catalog_courses_besides_the_four_and_the_second_hygiene_version()
    {
        var plan = SeedPlan.Demo;
        var catalog = Catalog();

        typeof(SeedPlan).Assembly.GetManifestResourceNames().ShouldContain(
            name => name.EndsWith("demo-catalog.json", StringComparison.Ordinal),
            "The catalog is data, embedded in the seeder.");
        catalog.Count.ShouldBeGreaterThanOrEqualTo(
            100,
            "The catalog shows at least 100 courses besides the four of #457.");
        plan.Courses.Select(course => course.Title).ShouldBe(
            [.. TheFour, .. catalog.Select(course => course.Title)],
            ignoreOrder: true);
        catalog.ShouldAllBe(course => course.SecondVersionChapters.Count == 0, "Catalog courses have one version.");
        plan.Courses.Where(course => course.SecondVersionChapters.Count > 0).Select(course => course.Title).ShouldBe(
            [TheFour[0]],
            "Hygiene keeps its second version.");
    }

    [Fact]
    public void Every_course_title_is_unique_starts_with_Demo_and_has_at_most_150_characters()
    {
        Catalog();
        var titles = SeedPlan.Demo.Courses.Select(course => course.Title).ToList();

        titles.ShouldBeUnique("The seeder finds a course by its title.");
        titles.Where(title => !title.StartsWith(
            "Demo: ",
            StringComparison.Ordinal)).ShouldBeEmpty("Every title marks the course as demo data.");
        titles.Where(title => title.Length > TitleLimit).ShouldBeEmpty($"CourseTitle allows at most {TitleLimit} characters.");
        titles.Where(string.IsNullOrWhiteSpace).ShouldBeEmpty();
    }

    [Fact]
    public void Every_description_is_plain_text_of_1_to_500_characters()
    {
        Catalog();
        foreach (var course in SeedPlan.Demo.Courses)
        {
            var description = course.Description;
            description.ShouldNotBeNullOrWhiteSpace($"{course.Title} has no description; Editorial requires one to submit.");
            description.Length.ShouldBeInRange(
                1,
                DescriptionLimit,
                $"{course.Title}'s description has {description.Length} characters; CourseDescription allows 1 to {DescriptionLimit}.");
            MarkdownMarkers.Where(marker => description.Contains(marker, StringComparison.Ordinal))
                .ShouldBeEmpty($"{course.Title}'s description is plain text, without Markdown: {description}");
            description.Where(character => char.IsControl(character) && character is not '\n' and not '\t')
                .Select(character => (int)character).ShouldBeEmpty($"{course.Title}'s description holds a control character other than a line break or a tab.");
        }
    }

    [Fact]
    public void Every_catalog_course_starts_with_a_text_chapter_and_has_3_or_4_chapters_with_unique_titles_of_at_most_150_characters()
    {
        foreach (var course in Catalog())
        {
            course.Chapters.Count.ShouldBeInRange(3, 4, $"{course.Title} has {course.Chapters.Count} chapters.");
            course.Chapters[0].Video.ShouldBeNull($"{course.Title}'s first chapter is a text chapter, so a Started learner never waits.");
            course.Chapters[0].Text.ShouldNotBeNullOrWhiteSpace($"{course.Title}'s first chapter is a text chapter.");
            course.Chapters.Select(chapter => chapter.Title).ShouldBeUnique($"{course.Title}'s chapters are found by title.");
            foreach (var chapter in course.Chapters)
            {
                chapter.Title.ShouldNotBeNullOrWhiteSpace();
                chapter.Title.Length.ShouldBeLessThanOrEqualTo(TitleLimit, $"{course.Title}: {chapter.Title}");
                ((chapter.Text is null) != (chapter.Video is null)).ShouldBeTrue($"{course.Title}: {chapter.Title} is either a text or a video chapter.");
                if (chapter.Text is not null)
                {
                    chapter.Text.ShouldNotBeNullOrWhiteSpace($"{course.Title}: {chapter.Title} has a blank text.");
                }
            }
        }
    }

    [Fact]
    public void Every_catalog_course_has_2_to_4_questions_each_on_a_text_chapter_with_three_options_one_correct()
    {
        foreach (var course in Catalog())
        {
            var questions = course.Chapters.SelectMany(chapter => chapter.Questions.Select(question => (chapter, question))).ToList();
            questions.Count.ShouldBeInRange(2, 4, $"{course.Title} has {questions.Count} questions.");
            questions.Select(each => each.question.Text).ShouldBeUnique($"{course.Title}'s questions are matched by their text.");
            foreach (var (chapter, question) in questions)
            {
                chapter.Video.ShouldBeNull($"{course.Title}: '{question.Text}' is asked on the video chapter {chapter.Title}.");
                question.Text.ShouldNotBeNullOrWhiteSpace();
                question.Text.Length.ShouldBeLessThanOrEqualTo(QuestionLimit, $"{course.Title}: '{question.Text}'");
                question.Options.Count.ShouldBe(3, $"{course.Title}: '{question.Text}'");
                question.Options.Count(option => option.Correct).ShouldBe(
                    1,
                    $"{course.Title}: '{question.Text}' has one correct option.");
                question.Options.Select(option => option.Text).ShouldBeUnique($"{course.Title}: '{question.Text}': the seeder matches options by text.");
                question.Options.ShouldAllBe(
                    option => !string.IsNullOrWhiteSpace(option.Text) && option.Text.Length <= OptionLimit,
                    $"{course.Title}: '{question.Text}'");
            }
        }
    }

    [Fact]
    public void Every_blueprint_asks_every_question_with_80_percent_and_12_or_24_months()
    {
        foreach (var course in Catalog())
        {
            var questions = course.Chapters.Sum(chapter => chapter.Questions.Count);
            course.Blueprint.Questions.ShouldBe(questions, $"{course.Title}'s blueprint asks every question.");
            course.Blueprint.PassingScorePercent.ShouldBe(80, course.Title);
            course.Blueprint.ValidityMonths.ShouldBeOneOf([12, 24], course.Title);
        }
    }

    [Fact]
    public void The_catalog_covers_at_least_10_topic_groups_each_with_at_least_5_courses()
    {
        var catalog = Catalog();
        catalog.Where(course => string.IsNullOrWhiteSpace(course.Topic)).Select(course => course.Title).ShouldBeEmpty("Every catalog course names its topic group.");

        var groups = catalog.GroupBy(
            course => course.Topic,
            StringComparer.Ordinal).ToDictionary(
                group => group.Key ?? string.Empty,
                group => group.Count(),
                StringComparer.Ordinal);

        groups.Count.ShouldBeGreaterThanOrEqualTo(
            10,
            $"Topic groups: {string.Join(", ", groups.Select(group => $"{group.Key}={group.Value}"))}");
        groups.Where(group => group.Value < 5).Select(group => $"{group.Key}={group.Value}").ShouldBeEmpty("No topic group has fewer than 5 courses.");
        SeedPlan.Demo.Courses.Where(course => TheFour.Contains(
            course.Title,
            StringComparer.Ordinal)).ShouldAllBe(
                course => course.Topic == null,
                "The four courses of #457 are no catalog course.");
    }

    /// <summary>
    /// #505's done-when: each catalog course has a thumbnail and at least one video chapter, both media the manifest pins, a
    /// thumbnail an image and a video chapter a video, so the card views show a picture and a learner can play a video.
    /// </summary>
    [Fact]
    public void Every_catalog_course_has_a_thumbnail_and_a_video_chapter_the_manifest_pins()
    {
        var media = SeedPlan.Demo.Media.ToDictionary(item => item.Id, StringComparer.Ordinal);

        foreach (var course in Catalog())
        {
            course.Thumbnail.ShouldNotBeNull($"{course.Title} has no thumbnail.");
            media.ShouldContainKey(
                course.Thumbnail,
                $"{course.Title}'s thumbnail {course.Thumbnail} is not in demo-media.json.");
            media[course.Thumbnail].Kind.ShouldBe(
                DemoMediaKind.Image,
                $"{course.Title}'s thumbnail {course.Thumbnail} is not an image.");

            List<string> videos = [.. course.Chapters.Select(chapter => chapter.Video).OfType<string>()];
            videos.ShouldNotBeEmpty($"{course.Title} has no video chapter.");
            foreach (var video in videos)
            {
                media.ShouldContainKey(video, $"{course.Title}'s video {video} is not in demo-media.json.");
                media[video].Kind.ShouldBe(DemoMediaKind.Video, $"{course.Title}'s video {video} is not a video.");
            }
        }
    }

    /// <summary>#505: the approved list of 26 clips, each with its poster image; nothing pinned goes unused.</summary>
    [Fact]
    public void The_manifest_pins_the_approved_26_clips_with_their_images_and_the_catalog_uses_every_item()
    {
        var media = SeedPlan.Demo.Media;
        var catalog = Catalog();
        HashSet<string> used = [.. catalog.Select(course => course.Thumbnail).OfType<string>(), .. catalog.SelectMany(course => course.Chapters).Select(chapter => chapter.Video).OfType<string>()];

        media.Count(item => item.Kind == DemoMediaKind.Video).ShouldBe(26);
        media.Count(item => item.Kind == DemoMediaKind.Image).ShouldBe(26);
        media.Select(item => item.Id).Where(id => !used.Contains(id)).ShouldBeEmpty("Every pinned item is used by a catalog course.");
        new DemoMediaManifest(media).Validate(DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime)).ShouldBeEmpty("The committed manifest has no problem.");
    }

    /// <summary>
    /// #595: <c>DemoSeeder:CatalogCourses</c> limits the demo plan to the four courses of #457 and the first catalog courses
    /// of <c>demo-catalog.json</c>, in its order; the manifest and the scenarios, which all name the four, stay as they are.
    /// </summary>
    [Fact]
    public void The_demo_plan_limited_to_three_catalog_courses_keeps_the_four_and_the_first_three_of_the_catalog()
    {
        var plan = SeedPlan.Demo;
        List<string> theFour = [.. plan.Courses.Where(course => course.Topic == null).Select(course => course.Title)];
        theFour.ShouldBe(TheFour, ignoreOrder: true);

        var limited = plan.WithCatalogCourses(3);

        limited.Courses.Select(course => course.Title).ShouldBe(
            [.. theFour, .. FirstCatalogTitles(3)],
            "The four in their order, then demo-catalog.json's first three.");
        limited.Media.ShouldBe(plan.Media, "The whole manifest is still validated.");
        limited.Scenarios.ShouldBe(plan.Scenarios, "Every scenario names one of the four.");
    }

    /// <summary>The titles of the first <paramref name="count"/> courses of the embedded <c>demo-catalog.json</c>, in its order.</summary>
    private static List<string> FirstCatalogTitles(int count)
    {
        using var stream = typeof(SeedPlan).Assembly.GetManifestResourceStream("demo-catalog.json").ShouldNotBeNull();
        var catalog = JsonNode.Parse(stream).ShouldNotBeNull();
        return [.. catalog["courses"].ShouldNotBeNull().AsArray().Take(count).Select(course => course?["title"]?.GetValue<string>() ?? string.Empty)];
    }

    /// <summary>The plan's catalog courses: every course but the four of #457. A plan without any fails the test.</summary>
    private static List<DemoCourse> Catalog()
    {
        List<DemoCourse> catalog = [.. SeedPlan.Demo.Courses.Where(course => !TheFour.Contains(
            course.Title,
            StringComparer.Ordinal))];
        catalog.ShouldNotBeEmpty("The plan has no catalog course besides the four of #457.");
        return catalog;
    }
}
