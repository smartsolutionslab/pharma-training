using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #509 across Editorial's real publish: the course's description reaches Compliance in V2, and its thumbnail in the
/// release, which Compliance copies into its own container. The learner's dashboard answers both for an assigned course,
/// the thumbnail as a read URL Compliance signed on its own copy as an image attachment (ADR 0051, docs/adr/0002). Each
/// test has a pharmacy of its own, where developer is the manager and employee-a an employee.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Compliance")]
[Trait("Module", "Editorial")]
public class ComplianceMyAssignmentThumbnailTests(AspireFixture aspire)
{
    private const string StartedType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";
    private const string VersionsById = "select count(*) from compliance.course_versions where id = @id";

    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly Lazy<TimeZoneInfo> GermanTime = new(() => TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

    private readonly OrganisationDatabase organisation = new(aspire);

    [Fact]
    public async Task An_assigned_course_published_with_a_thumbnail_is_on_the_learners_dashboard_with_a_url_on_compliances_own_copy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = await PharmacyAsync(cancellationToken);
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        var published = await PublishedWithDetailsAsync(
            editor,
            publisher,
            "Kühlkette vom Wareneingang bis zur Abgabe.",
            cancellationToken);
        await WaitUntilHeldAsync(published.Id, cancellationToken);
        await AssignAsync(pharmacy, published.CourseId, cancellationToken);

        var row = await WaitForRowAsync(
            pharmacy,
            published.CourseId,
            candidate => candidate.ThumbnailUrl is not null,
            "a thumbnail URL",
            cancellationToken);

        row.Description.ShouldBe("Kühlkette vom Wareneingang bis zur Abgabe.");
        var url = row.ThumbnailUrl.ShouldNotBeNull();
        url.AbsolutePath.ShouldEndWith($"/compliance/course-versions/{published.Id:D}/thumbnail.png");
        url.AbsolutePath.ShouldNotContain("/editorial/");
        var query = HttpUtility.ParseQueryString(url.Query);
        query["sp"].ShouldBe("r");
        DateTimeOffset.Parse(query["se"].ShouldNotBeNull(), CultureInfo.InvariantCulture)
            .ShouldBeLessThanOrEqualTo(TimeProvider.System.GetUtcNow().AddMinutes(15).AddSeconds(1));
        using var fetched = await Storage.GetAsync(url, cancellationToken);
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK, await fetched.Content.ReadAsStringAsync(cancellationToken));
        fetched.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/png");
        fetched.Content.Headers.ContentDisposition.ShouldNotBeNull().DispositionType.ShouldBe("attachment");
        (await fetched.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(SmallPng);
    }

    [Fact]
    public async Task An_assigned_course_published_without_a_thumbnail_is_on_the_learners_dashboard_without_a_url()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = await PharmacyAsync(cancellationToken);
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        var published = await PublishedAsync(editor, publisher, cancellationToken);
        await WaitUntilHeldAsync(published.Id, cancellationToken);
        await AssignAsync(pharmacy, published.CourseId, cancellationToken);

        var row = await WaitForRowAsync(
            pharmacy,
            published.CourseId,
            candidate => candidate.Description is not null,
            "a description",
            cancellationToken);

        row.Description.ShouldBe("Was die Apotheke täglich für saubere Hände tut.");
        row.ThumbnailUrl.ShouldBeNull();
    }

    private static Uri MyAssignmentsUri(Guid pharmacy) => new(
        $"/compliance/me/assignments?pharmacyId={pharmacy}",
        UriKind.Relative);

    private static Uri AssignmentsUri(Guid pharmacy) => new(
        $"/compliance/pharmacies/{pharmacy}/assignments",
        UriKind.Relative);

    private static DateOnly DayInGermany(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, GermanTime.Value).DateTime);

    private static MembershipEvent Started(
        Guid personId,
        Guid pharmacyId,
        string displayName,
        string jobFunction,
        string role) =>
        new(
            Guid.CreateVersion7(),
            personId,
            pharmacyId,
            displayName,
            jobFunction,
            role,
            TimeProvider.System.GetUtcNow(),
            new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()));

    /// <summary>A pharmacy of its own in Compliance: developer as its manager, employee-a as its employee.</summary>
    private async Task<Guid> PharmacyAsync(CancellationToken cancellationToken)
    {
        var pharmacy = Guid.CreateVersion7();
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync("developer"), pharmacy, "Mara Manager", "Pharmacist", "Manager"),
            cancellationToken);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync("employee-a"), pharmacy, "Anna Arndt", "Pta", "Employee"),
            cancellationToken);
        return pharmacy;
    }

    /// <summary>Waits until Compliance holds the version Editorial published, so the course can be assigned.</summary>
    private async Task WaitUntilHeldAsync(
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (await ComplianceDatabase.CountAsync(aspire, VersionsById, courseVersionId, cancellationToken) == 0)
        {
            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"Compliance held no course version {courseVersionId} after {WaitTimeout.TotalSeconds} s.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>The manager, developer, assigns the course to employee-a through the edge, due in a month.</summary>
    private async Task AssignAsync(
        Guid pharmacy,
        Guid course,
        CancellationToken cancellationToken)
    {
        using var manager = await aspire.CreateHostClientAsync("developer");
        var person = await organisation.SubjectOfAsync("employee-a");
        var dueDate = DayInGermany(TimeProvider.System.GetUtcNow()).AddDays(30);
        var payload = new { courseId = course, personIds = new[] { person }, dueDate };
        using var response = await manager.PostAsJsonAsync(AssignmentsUri(pharmacy), payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        JsonSerializer.Deserialize<AssignmentAnswer>(
            body,
            JsonSerializerOptions.Web).ShouldNotBeNull().Assigned.ShouldHaveSingleItem();
    }

    /// <summary>Reads employee-a's dashboard until the course's row answers what the test waits for.</summary>
    private async Task<MyAssignment> WaitForRowAsync(
        Guid pharmacy,
        Guid course,
        Func<MyAssignment, bool> arrived,
        string what,
        CancellationToken cancellationToken)
    {
        using var anna = await aspire.CreateHostClientAsync("employee-a");
        var started = TimeProvider.System.GetTimestamp();
        var last = "nothing";
        while (true)
        {
            using var response = await anna.GetAsync(MyAssignmentsUri(pharmacy), cancellationToken);
            last = await response.Content.ReadAsStringAsync(cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, last);
            var row = JsonSerializer.Deserialize<MyAssignmentsPage>(
                last,
                JsonSerializerOptions.Web).ShouldNotBeNull().Items.Single(candidate => candidate.CourseId == course);
            if (arrived(row)) return row;

            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"GET {MyAssignmentsUri(pharmacy)} answered no {what} for course {course} after {WaitTimeout.TotalSeconds} s; it last answered {last}.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    private sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    private sealed record MembershipEvent(
        Guid MembershipId,
        Guid PersonId,
        Guid PharmacyId,
        string DisplayName,
        string JobFunction,
        string Role,
        DateTimeOffset StartedAt,
        EventMetadata Metadata);

    private sealed record AssignmentAnswer(IReadOnlyList<AssignedLearner> Assigned);

    private sealed record AssignedLearner(
        Guid PersonId,
        Guid AssignmentId);

    private sealed record MyAssignmentsPage(
        IReadOnlyList<MyAssignment> Items,
        int TotalCount);

    private sealed record MyAssignment(
        Guid AssignmentId,
        Guid CourseId,
        string CourseTitle,
        string? Description,
        Uri? ThumbnailUrl);
}
