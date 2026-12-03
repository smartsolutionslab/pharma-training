using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// Walks the plan through the edge, Keycloak and Mailpit, each step looking up before it acts: the users, the pharmacies
/// and their members, every course's first version, the scenarios on first versions, the second versions, then the
/// scenarios on those, so a first version is passed before its successor supersedes it; then the catalog courses of #505
/// and their scenarios, so the core demo data is in place before any stock media is downloaded. Reports what it uploaded
/// and answers how much it created.
/// </summary>
internal static class Seeder
{
    private static readonly TimeZoneInfo Germany = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static async Task<int> SeedAsync(
        SeedPlan plan,
        SeederSettings settings,
        EdgeRealm realm,
        HttpClient http,
        TimeProvider time,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        CheckMedia(plan, time);
        var (authority, clientId) = realm;
        var count = new SeedCount();
        var poller = new Poller(time, settings.PollTimeout);

        var administration = new KeycloakUsers(http, settings, authority);
        foreach (var user in plan.Users)
        {
            if (await administration.EnsureAsync(user, cancellationToken))
            {
                count.Add();
            }
        }

        var signIn = new KeycloakSignIn(http, authority, clientId, settings.WebOrigin);
        var edge = new EdgeClient(
            http,
            settings.EdgeUrl,
            (user, token) => signIn.SignInAsync(user, settings.PasswordOf(user), token),
            poller);
        var users = plan.Users.ToDictionary(user => user.Username, StringComparer.Ordinal);

        var pharmacies = new PharmacySeeding(
            edge,
            new Mailbox(http, settings.MailpitUrl, settings.MailpitAuth, poller),
            users,
            count,
            output);
        foreach (var pharmacy in plan.Pharmacies)
        {
            await pharmacies.EnsureAsync(pharmacy, cancellationToken);
        }

        var uploads = new MediaUploads(
            edge,
            http,
            new MediaLibrary(http, settings.MediaMirror, time),
            plan.Media,
            plan.Editors.Author,
            settings.Staging);
        var courses = new CourseSeeding(plan.Editors, edge, uploads, count, output);
        var scenarios = new ScenarioSeeding(plan, edge, poller, pharmacies, courses, time, count, output);
        var catalog = plan.Courses.Where(course => course.Topic is not null).Select(course => course.Title).ToHashSet(StringComparer.Ordinal);
        var passes = new (int Number, Func<DemoCourse, bool> Courses, Func<DemoScenario, bool> Scenarios)[]
        {
            (1, course => course.Topic is null, scenario => scenario.CourseVersion == 1 && !catalog.Contains(scenario.Course)),
            (2, course => course.Topic is null && course.SecondVersionChapters.Count > 0, scenario => scenario.CourseVersion == 2 && !catalog.Contains(scenario.Course)),
            (1, course => course.Topic is not null, scenario => catalog.Contains(scenario.Course)),
        };
        foreach (var (number, which, driven) in passes)
        {
            courses.BeginPass();
            foreach (var course in plan.Courses.Where(which))
            {
                await courses.EnsureAsync(course, number, cancellationToken);
            }

            foreach (var scenario in plan.Scenarios.Where(driven))
            {
                await scenarios.DriveAsync(scenario, cancellationToken);
            }
        }

        if (uploads.Report() is { } report)
        {
            output.WriteLine(report);
        }

        return count.Created;
    }

    /// <summary>
    /// The media manifest is valid on the day of the run, and every video and thumbnail the plan names is in it with its
    /// kind; otherwise the run stops before it calls anything.
    /// </summary>
    private static void CheckMedia(
        SeedPlan plan,
        TimeProvider time)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Germany).DateTime);
        var problems = new DemoMediaManifest(plan.Media).Validate(today);
        if (problems.Count > 0)
        {
            throw new SeedingException($"The media manifest is not valid: {string.Join("; ", problems)}.");
        }

        var kinds = plan.Media.ToDictionary(item => item.Id, item => item.Kind, StringComparer.Ordinal);
        var named = plan.Courses.SelectMany(course => course.Chapters.Concat(course.SecondVersionChapters)
            .Select(chapter => chapter.Video).OfType<string>().Select(video => (Id: video, Kind: DemoMediaKind.Video, course.Title))
            .Concat(new[] { course.Thumbnail }.OfType<string>().Select(image => (Id: image, Kind: DemoMediaKind.Image, course.Title))));
        var missing = named.Where(each => !kinds.TryGetValue(each.Id, out var kind) || kind != each.Kind).ToList();
        if (missing.Count > 0)
        {
            throw new SeedingException(string.Create(
                CultureInfo.InvariantCulture,
                $"The plan names media the manifest does not hold: {string.Join(", ", missing.Select(each => $"{each.Title}: {each.Kind} {each.Id}"))}."));
        }
    }
}
