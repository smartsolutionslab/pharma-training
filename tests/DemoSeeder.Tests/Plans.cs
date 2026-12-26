using System.Security.Cryptography;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// Small plans for the unit tests, built from the same records as the demo plan: three editors, one pharmacy with a manager
/// and five employees, one course of two text chapters with a question each (the plan lists the correct option first),
/// optionally with a second version adding a chapter, and the scenarios a test names. A plan with media (#505) has video
/// courses instead: a text chapter, a video chapter of <see cref="Video"/> and another text chapter, with
/// <see cref="Image"/> as their thumbnail, and its manifest of those two items: synthetic bytes, pinned by their real
/// length and sha256, at Pexels' CDN URLs, which <see cref="ServeMedia"/> makes the fake answer.
/// </summary>
internal static class Plans
{
    public const string Author = "demo-autorin";

    public const string Approver = "demo-pruefer";

    public const string Publisher = "demo-freigabe";

    public const string Manager = "demo-test-leitung";

    public const string Pharmacy = "Demo-Apotheke Test";

    public const string Course = "Demo: Testkurs";

    public const string VideoCourse = "Demo: Videokurs";

    public const string VideoChapter = "Das Video";

    public const string VideoDownload = "https://videos.pexels.com/video-files/1/test-video-1_960_540_25fps.mp4";

    public const string ImageDownload = "https://images.pexels.com/photos/1/pexels-photo-1.jpeg?auto=compress&cs=tinysrgb&w=640";

    public static readonly string[] Employees = ["demo-test-1", "demo-test-2", "demo-test-3", "demo-test-4", "demo-test-5"];

    /// <summary>An MP4's leading box, <c>ftyp</c> with the major brand <c>isom</c>, padded to 300 bytes.</summary>
    public static readonly IReadOnlyList<byte> VideoBytes = Padded(
        [0x00, 0x00, 0x00, 0x18, .. "ftypisom"u8, 0x00, 0x00, 0x02, 0x00, .. "isomiso2"u8],
        300);

    /// <summary>A JPEG's signature, padded to 200 bytes.</summary>
    public static readonly IReadOnlyList<byte> ImageBytes = Padded(
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, .. "JFIF"u8, 0x00],
        200);

    /// <summary>A 20-second clip on Pexels' video CDN.</summary>
    public static readonly DemoMedia Video = new(
        Id: "test-video-1",
        Kind: DemoMediaKind.Video,
        ContentType: "video/mp4",
        Title: "Hände werden desinfiziert",
        SourcePage: "https://www.pexels.com/video/test-video-1/",
        Download: VideoDownload,
        Author: "Test Autorin",
        AuthorPage: "https://www.pexels.com/@test-autorin/",
        License: "Pexels License",
        LicenseUrl: "https://www.pexels.com/license/",
        CheckedOn: new DateOnly(2026, 3, 1),
        CheckedBy: "claude-local/lane-backend",
        Sha256: Sha256Of(VideoBytes),
        Bytes: VideoBytes.Count,
        DurationSeconds: 20,
        Width: 960,
        Height: 540);

    /// <summary>A photo on Pexels' image CDN, pinned to one rendition by its query.</summary>
    public static readonly DemoMedia Image = new(
        Id: "test-image-1",
        Kind: DemoMediaKind.Image,
        ContentType: "image/jpeg",
        Title: "Regal in einer Apotheke",
        SourcePage: "https://www.pexels.com/photo/test-image-1/",
        Download: ImageDownload,
        Author: "Test Fotograf",
        AuthorPage: null,
        License: "Pexels License",
        LicenseUrl: "https://www.pexels.com/license/",
        CheckedOn: new DateOnly(2026, 3, 1),
        CheckedBy: "claude-local/lane-backend",
        Sha256: Sha256Of(ImageBytes),
        Bytes: ImageBytes.Count,
        DurationSeconds: null,
        Width: 640,
        Height: 427);

    public static SeedPlan OnePharmacyOneCourse(params DemoScenario[] scenarios) => Plan(
        secondVersion: false,
        scenarios);

    public static SeedPlan WithSecondVersion(params DemoScenario[] scenarios) => Plan(secondVersion: true, scenarios);

    /// <summary>An employee's course, due in <paramref name="dueInDays"/> days, and what they do on its version.</summary>
    public static DemoScenario Scenario(
        string learner,
        DemoOutcome outcome,
        int dueInDays = 30,
        int version = 1,
        int? recurrenceMonths = null) =>
        new(Pharmacy, [learner], Course, version, dueInDays, recurrenceMonths, outcome);

    public static DemoChapter Chapter(int number)
    {
        IReadOnlyList<DemoOption> options =
        [
            new DemoOption($"Richtig {number}", true),
            new DemoOption($"Falsch {number}a", false),
            new DemoOption($"Falsch {number}b", false),
        ];

        IReadOnlyList<DemoQuestion> questions = [new DemoQuestion($"Frage zu Kapitel {number}?", options)];
        return new(Title: $"Kapitel {number}", Text: $"Text des Kapitels {number}.", Video: null, Questions: questions);
    }

    /// <summary>One video course, <see cref="VideoCourse"/>, with its thumbnail, and the scenarios a test names on it.</summary>
    public static SeedPlan WithMedia(params DemoScenario[] scenarios) => WithMedia(
        courses: 1,
        thumbnail: true,
        scenarios);

    /// <summary>
    /// Video courses that all play <see cref="Video"/> and, with <paramref name="thumbnail"/>, show <see cref="Image"/>:
    /// one is <see cref="VideoCourse"/>, more are <c>Demo: Videokurs 1</c>, <c>2</c> and so on.
    /// </summary>
    public static SeedPlan WithMedia(
        int courses,
        bool thumbnail,
        params DemoScenario[] scenarios) =>
        Plan(secondVersion: false, scenarios) with
        {
            Courses = [.. Enumerable.Range(
                1,
                courses).Select(number => VideoCourseOf(
                    courses == 1 ? VideoCourse : $"{VideoCourse} {number}",
                    thumbnail))],
            Media = [Video, Image],
        };

    /// <summary>
    /// A plan with a catalog (#595): <see cref="Course"/>, text alone and without a topic, followed by
    /// <paramref name="catalogCourses"/> catalog courses <c>Demo: Katalogkurs 1</c>, <c>2</c> and so on, each with the topic
    /// <c>Testthema</c>, a video chapter of <see cref="Video"/> and <see cref="Image"/> as its thumbnail.
    /// </summary>
    public static SeedPlan WithCatalog(int catalogCourses) =>
        WithMedia() with
        {
            Courses =
            [
                new DemoCourse(
                    Course,
                    "Beschreibung der Schulung.",
                    [Chapter(1), Chapter(2)],
                    new DemoBlueprint(2, 80, 12),
                    []),
                .. Enumerable.Range(
                    1,
                    catalogCourses).Select(number => VideoCourseOf(
                    CatalogCourse(number),
                    thumbnail: true) with { Topic = "Testthema" }),
            ],
        };

    /// <summary>The title of catalog course <paramref name="number"/> of <see cref="WithCatalog"/>.</summary>
    public static string CatalogCourse(int number) => $"Demo: Katalogkurs {number}";

    /// <summary>
    /// <see cref="VideoCourse"/> as text alone, without its video chapter or thumbnail: as a course published before #505
    /// holds it.
    /// </summary>
    public static SeedPlan WithTextOnlyVideoCourse() =>
        Plan(secondVersion: false, []) with
        {
            Courses = [new DemoCourse(
                VideoCourse,
                "Beschreibung des Videokurses.",
                [Chapter(1), Chapter(3)],
                new DemoBlueprint(2, 80, 12),
                [])],
        };

    /// <summary>An employee's <see cref="VideoCourse"/>, due in 30 days, and what they do on it.</summary>
    public static DemoScenario VideoScenario(
        string learner,
        DemoOutcome outcome) => new(Pharmacy, [learner], VideoCourse, 1, 30, null, outcome);

    /// <summary>Makes the fake's CDNs answer <see cref="Video"/> and <see cref="Image"/> at their download URLs.</summary>
    public static void ServeMedia(FakeApplication app)
    {
        app.Media.Serve(new Uri(VideoDownload), VideoBytes, "video/mp4");
        app.Media.Serve(new Uri(ImageDownload), ImageBytes, "image/jpeg");
    }

    public static string Sha256Of(IReadOnlyList<byte> content) => Convert.ToHexStringLower(SHA256.HashData([.. content]));

    private static DemoCourse VideoCourseOf(
        string title,
        bool thumbnail)
    {
        IReadOnlyList<DemoChapter> chapters =
        [
            Chapter(1),
            new DemoChapter(Title: VideoChapter, Text: null, Video: Video.Id, Questions: []),
            Chapter(3),
        ];

        return new DemoCourse(
        title,
        "Beschreibung des Videokurses.",
        chapters,
        new DemoBlueprint(2, 80, 12),
        []) with
        {
            Thumbnail = thumbnail ? Image.Id : null,
        };
    }

    private static byte[] Padded(
        byte[] head,
        int length) => [.. head, .. Enumerable.Repeat((byte)0x20, length - head.Length)];

    private static SeedPlan Plan(
        bool secondVersion,
        DemoScenario[] scenarios)
    {
        IReadOnlyList<DemoUser> users =
        [
            new DemoUser(Author, "Petra", "Autorin", $"{Author}@example.com", "editor"),
            new DemoUser(Approver, "Jonas", "Prüfer", $"{Approver}@example.com", "editor"),
            new DemoUser(Publisher, "Lena", "Freigabe", $"{Publisher}@example.com", "editor"),
            new DemoUser(Manager, "Andrea", "Brandt", $"{Manager}@example.com", null),
            .. Employees.Select((employee, index) => new DemoUser(
                employee,
                "Person",
                $"Nummer {index + 1}",
                $"{employee}@example.com",
                null)),
        ];

        IReadOnlyList<DemoPharmacy> pharmacies =
        [
            new DemoPharmacy(
                Pharmacy,
                Manager,
                [.. Employees.Select(employee => new DemoEmployee(employee, DemoJobFunction.Pta))]),
        ];
        IReadOnlyList<DemoCourse> courses =
        [
            new DemoCourse(
                Course,
                "Beschreibung der Schulung.",
                [Chapter(1), Chapter(2)],
                new DemoBlueprint(2, 80, 12),
                secondVersion ? [Chapter(3)] : []),
        ];
        return new(new DemoEditors(Author, Approver, Publisher), users, pharmacies, courses, scenarios);
    }
}
