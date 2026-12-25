using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// The catalog courses of #505 as data, embedded in the seeder as <c>demo-catalog.json</c>: for each course its title,
/// topic group, description, the validity of its certificates and its chapters, each a text (<c>text</c>) or a video of
/// the media manifest (<c>video</c>), with its single-choice questions (one correct option, two wrong ones). The blueprint
/// asks every question and passes at 80 percent.
/// </summary>
internal static class DemoCatalog
{
    public const int PassingScorePercent = 80;

    private const string ResourceName = "demo-catalog.json";

    public static IReadOnlyList<DemoCourse> Load() => Parse(EmbeddedResource.Read(ResourceName));

    public static IReadOnlyList<DemoCourse> Parse(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new JsonException("The catalog is empty.");
        return [.. Json.Items(root, "courses").Select(Course)];
    }

    private static DemoCourse Course(JsonNode node)
    {
        var title = Required(node, "title", "A catalog course");
        List<DemoChapter> chapters = [.. Json.Items(node, "chapters").Select(chapter => Chapter(chapter, title))];
        var blueprint = new DemoBlueprint(
            chapters.Sum(chapter => chapter.Questions.Count),
            PassingScorePercent,
            Json.Int(node, "validityMonths"));
        return new DemoCourse(title, Required(node, "description", title), chapters, blueprint, [])
        {
            Topic = Required(node, "topic", title),
            Thumbnail = Json.Text(node, "thumbnail"),
        };
    }

    private static DemoChapter Chapter(
        JsonNode node,
        string course) => new(
        Required(node, "title", course),
        Json.Text(node, "text"),
        Json.Text(node, "video"),
        [.. Json.Items(node, "questions").Select(question => Question(question, course))]);

    private static DemoQuestion Question(
        JsonNode node,
        string course)
    {
        var text = Required(node, "text", course);
        IReadOnlyList<DemoOption> options =
        [
            new DemoOption(Required(node, "correct", course), true),
            .. Json.Items(node, "wrong").Select(wrong => new DemoOption(wrong.GetValue<string>(), false)),
        ];

        return new(text, options);
    }

    private static string Required(
        JsonNode node,
        string name,
        string where) =>
        Json.Text(node, name) ?? throw new JsonException($"{where} in {ResourceName} has no {name}.");
}
