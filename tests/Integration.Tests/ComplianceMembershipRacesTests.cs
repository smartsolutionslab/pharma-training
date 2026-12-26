using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// An assignment and the end of its learner's membership in the same pharmacy at the same moment (#678): each holds the
/// person in the pharmacy before it reads their membership, so whichever holds first commits first and the other reads
/// what it committed, and in no order does an assignment stay open for a person who left (docs/adr/0065). Each
/// interleaving is forced through a gate, a transaction the test holds on a row or key one side must wait for, and
/// followed by what Compliance's database shows (who waits behind the gate in <c>pg_locks</c>, the envelope's status in
/// its inbox), never by a sleep. Members and courses reach Compliance as their events, delivered and awaited one after
/// the other; each test has a pharmacy and a course of its own.
/// </summary>
[Trait("Module", "Compliance")]
public class ComplianceMembershipRacesTests(AspireFixture aspire)
{
    private const string StartedType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";
    private const string EndedType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipEndedV1";
    private const string PublishedType = CourseVersionClaimChecks.PublishedType;
    private const string EndingsById = "select count(*) from compliance.membership_endings where id = @id";
    private const string InPharmacy = "select count(*) from compliance.assignments where pharmacy_id = @id";
    private const string ActiveInPharmacy =
        "select count(*) from compliance.assignments where pharmacy_id = @id and status in ('Open', 'InProgress')";
    private const string MembershipEnded = "Mitgliedschaft beendet";
    private const string ComplianceService = "compliance";

    // The SqlState PostgreSQL ends a statement with that waited past its lock timeout.
    private const string LockNotAvailable = "55P03";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    // How long a line the service logged while answering may take to reach the fixture's watch.
    private static readonly TimeSpan LoggedWithin = TimeSpan.FromSeconds(30);

    private readonly OrganisationDatabase organisation = new(aspire);

    /// <summary>A hold the learner's ending keeps past the lock timeout is a lost race: 409, try again (docs/adr/0002).</summary>
    [Fact]
    public async Task An_assignment_whose_learner_is_held_past_the_lock_timeout_answers_409_concurrent_save_and_saves_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");

        await using (await ComplianceDatabase.HoldPersonInPharmacyAsync(
            aspire,
            setting.EmployeeA,
            setting.Pharmacy,
            cancellationToken))
        {
            using var response = await PostAssignmentAsync(
                manager,
                setting.Pharmacy,
                course,
                [setting.EmployeeA],
                cancellationToken);

            await ShouldBeRefusedAsync(
                response,
                HttpStatusCode.Conflict,
                "compliance.concurrent-save",
                cancellationToken);
        }

        (await CountAsync(InPharmacy, setting.Pharmacy, cancellationToken)).ShouldBe(0);
    }

    /// <summary>
    /// A hold of an assignment's learners that waited past its lock timeout is answered as a lost race, without an
    /// exception, so nothing else logs it (#678's review). It leaves a warning of its own, as a save that lost a race does
    /// (<c>ModuleUnitOfWork.TryCommitAsync</c>), naming the SqlState and the pharmacy, never the person.
    /// </summary>
    [Fact]
    public async Task An_assignment_whose_learner_is_held_past_the_lock_timeout_logs_a_warning_naming_the_sql_state_and_the_pharmacy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        using var logged = aspire.ServiceLogs.WatchLines(ComplianceService);

        await using (await ComplianceDatabase.HoldPersonInPharmacyAsync(
            aspire,
            setting.EmployeeA,
            setting.Pharmacy,
            cancellationToken))
        {
            using var response = await PostAssignmentAsync(
                manager,
                setting.Pharmacy,
                course,
                [setting.EmployeeA],
                cancellationToken);

            await ShouldBeRefusedAsync(
                response,
                HttpStatusCode.Conflict,
                "compliance.concurrent-save",
                cancellationToken);
        }

        var pharmacy = setting.Pharmacy.ToString();
        var found = await Eventually.UntilAsync(
            _ => Task.FromResult(logged.EntryNaming(LockNotAvailable, pharmacy)),
            seen => seen is not null,
            LoggedWithin,
            PollInterval,
            cancellationToken);
        var lines = logged.Lines;
        var naming = lines.Where(line => line.Contains(pharmacy, StringComparison.Ordinal));
        var entry = found.ShouldNotBeNull(
            $"compliance logged no line naming SqlState {LockNotAvailable} and pharmacy {pharmacy} for a hold that waited past its lock timeout; of the {lines.Count} lines it logged meanwhile, those naming the pharmacy: [{string.Join(" | ", naming)}]");
        entry[0].ShouldContain(
            "warn: ",
            customMessage: $"the hold's timeout was not logged as a warning: [{string.Join(" | ", entry)}]");
        var learner = setting.EmployeeA.ToString();
        entry.ShouldNotContain(
            line => line.Contains(learner, StringComparison.Ordinal),
            $"the warning names the learner: [{string.Join(" | ", entry)}]");
    }

    /// <summary>
    /// Two holders of overlapping persons cannot deadlock, since each takes the persons in one order, ascending by id: a
    /// request listing the larger id first still holds the smaller one when it comes to wait for the larger. Once that is
    /// seen, the order is proven; the request then assigns both, or, on a machine slow enough to keep it waiting for the
    /// larger past its lock timeout, answers 409 and saves nothing.
    /// </summary>
    [Fact]
    public async Task An_assignment_holds_its_learners_in_ascending_order_whatever_order_it_lists_them()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var aFirst = setting.EmployeeA.CompareTo(setting.EmployeeB) < 0;
        var smaller = aFirst ? setting.EmployeeA : setting.EmployeeB;
        var larger = aFirst ? setting.EmployeeB : setting.EmployeeA;

        Task<HttpResponseMessage> assigning;
        await using (var gate = await ComplianceDatabase.HoldPersonInPharmacyAsync(
            aspire,
            larger,
            setting.Pharmacy,
            cancellationToken))
        {
            assigning = PostAssignmentAsync(manager, setting.Pharmacy, course, [larger, smaller], cancellationToken);
            await ComplianceDatabase.WaitUntilBlockedAsync(aspire, gate, 1, cancellationToken);

            var holdsSmaller = await ComplianceDatabase.HoldsPersonInPharmacyBehindAsync(
                aspire,
                gate,
                smaller,
                setting.Pharmacy,
                cancellationToken);
            holdsSmaller.ShouldBeTrue("the request waited for the larger id without holding the smaller one first");
        }

        using var response = await assigning;
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var answer = await AnswerAsync(response, cancellationToken);
            answer.Assigned.Select(learner => learner.PersonId).ShouldBe([larger, smaller], ignoreOrder: true);
            answer.Refused.ShouldBeEmpty();
        }
        else
        {
            // A machine slow enough to keep the request waiting for the larger id past its lock timeout.
            await ShouldBeRefusedAsync(
                response,
                HttpStatusCode.Conflict,
                "compliance.concurrent-save",
                cancellationToken);
            (await CountAsync(InPharmacy, setting.Pharmacy, cancellationToken)).ShouldBe(0);
        }
    }

    /// <summary>
    /// The issue's interleaving: the request has read the learner as a member and waits at its insert, behind a row the
    /// test holds, when the learner's membership ends. The ending waits for the request's hold, or gives up and is tried
    /// again, so it sweeps after the assignment is saved and cancels it; before #678 it swept first, found nothing, and the
    /// assignment stayed open.
    /// </summary>
    [Fact]
    public async Task A_membership_ending_between_an_assignments_check_and_its_save_leaves_no_open_assignment()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var ending = Guid.CreateVersion7();

        Task<HttpResponseMessage> assigning;
        await using (var gate = await ComplianceDatabase.HoldActiveAssignmentAsync(
            aspire,
            setting.EmployeeA,
            setting.Pharmacy,
            course,
            cancellationToken))
        {
            assigning = PostAssignmentAsync(manager, setting.Pharmacy, course, [setting.EmployeeA], cancellationToken);
            await ComplianceDatabase.WaitUntilBlockedAsync(aspire, gate, 1, cancellationToken);

            await ComplianceDatabase.SendAsync(
                aspire,
                EndedType,
                Ended(setting.EmployeeAMembership, setting.EmployeeA, setting.Pharmacy),
                ending,
                cancellationToken);
            await UntilAsync(
                async token =>
                    await InboxStatusAsync(ending, token) is "Handled" or "Scheduled"
                    || await BlockedAsync(gate, token) >= 2,
                "the ending was neither handled nor tried again, and did not wait behind the request",
                cancellationToken);
        }

        using var response = await assigning;
        var answer = await AnswerAsync(response, cancellationToken);
        var assigned = answer.Assigned.ShouldHaveSingleItem();
        assigned.PersonId.ShouldBe(setting.EmployeeA);
        await ComplianceDatabase.WaitUntilHandledAsync(aspire, ending, cancellationToken);

        var read = await ReadAsync(manager, setting.Pharmacy, assigned.AssignmentId, cancellationToken);
        read.Status.ShouldBe("Cancelled", "the assignment stayed open for a person who left the pharmacy");
        var change = read.History.ShouldHaveSingleItem();
        change.Kind.ShouldBe("Cancelled");
        change.ChangedBy.ShouldBe(setting.EmployeeA);
        change.Reason.ShouldBe(MembershipEnded);
        (await CountAsync(EndingsById, setting.EmployeeAMembership, cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// The mirror: the ending has swept and waits at its insert, behind a row the test holds, when the learner is
    /// assigned. The request waits for the ending's hold, then reads the ending and refuses the learner (or gives up past
    /// the lock timeout); before #678 it read the learner as a member, since the ending was not committed, and the
    /// assignment it saved stayed open.
    /// </summary>
    [Fact]
    public async Task An_assignment_made_while_a_membership_ending_is_saved_leaves_no_open_assignment()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var ending = Guid.CreateVersion7();

        Task<HttpResponseMessage> assigning;
        await using (var gate = await ComplianceDatabase.HoldMembershipEndingAsync(
            aspire,
            setting.EmployeeAMembership,
            setting.EmployeeA,
            setting.Pharmacy,
            cancellationToken))
        {
            await ComplianceDatabase.SendAsync(
                aspire,
                EndedType,
                Ended(setting.EmployeeAMembership, setting.EmployeeA, setting.Pharmacy),
                ending,
                cancellationToken);
            await ComplianceDatabase.WaitUntilBlockedAsync(aspire, gate, 1, cancellationToken);

            assigning = PostAssignmentAsync(manager, setting.Pharmacy, course, [setting.EmployeeA], cancellationToken);
            await UntilAsync(
                async token => assigning.IsCompleted || await BlockedAsync(gate, token) >= 2,
                "the request neither answered nor waited behind the ending",
                cancellationToken);
        }

        using var response = await assigning;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var answered = $"{(int)response.StatusCode} {body}";
        await ComplianceDatabase.WaitUntilHandledAsync(aspire, ending, cancellationToken);

        (await CountAsync(ActiveInPharmacy, setting.Pharmacy, cancellationToken)).ShouldBe(
            0,
            $"an assignment stayed open for a person who left the pharmacy; the request answered {answered}");
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var answer = JsonSerializer.Deserialize<AssignmentAnswer>(
                body,
                JsonSerializerOptions.Web).ShouldNotBeNull();
            answer.Assigned.ShouldBeEmpty(answered);
            var refused = answer.Refused.ShouldHaveSingleItem(answered);
            refused.PersonId.ShouldBe(setting.EmployeeA);
            refused.Code.ShouldBe("compliance.learner-not-a-member", answered);
        }
        else
        {
            // A machine slow enough to keep the request waiting past its lock timeout.
            await ShouldBeRefusedAsync(
                response,
                HttpStatusCode.Conflict,
                "compliance.concurrent-save",
                cancellationToken);
        }
    }

    /// <summary>
    /// An ending whose hold an assignment keeps past the lock timeout throws, and the delivery is tried again (1…32 s);
    /// once the hold is released, the retry stores the ending and cancels the assignment.
    /// </summary>
    [Fact]
    public async Task A_membership_ending_held_past_the_lock_timeout_is_tried_again_and_cancels_once_released()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await PharmacyAsync(cancellationToken);
        var course = await CourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var assignment = await AssignAsync(manager, setting.Pharmacy, course, setting.EmployeeA, cancellationToken);
        var ending = Guid.CreateVersion7();

        await using (await ComplianceDatabase.HoldPersonInPharmacyAsync(
            aspire,
            setting.EmployeeA,
            setting.Pharmacy,
            cancellationToken))
        {
            await ComplianceDatabase.SendAsync(
                aspire,
                EndedType,
                Ended(setting.EmployeeAMembership, setting.EmployeeA, setting.Pharmacy),
                ending,
                cancellationToken);
            await ComplianceDatabase.WaitUntilScheduledForRetryAsync(aspire, ending, cancellationToken);
        }

        await ComplianceDatabase.WaitUntilHandledAsync(aspire, ending, cancellationToken);
        var read = await ReadAsync(manager, setting.Pharmacy, assignment, cancellationToken);
        read.Status.ShouldBe("Cancelled");
        read.History.ShouldHaveSingleItem().Reason.ShouldBe(MembershipEnded);
        (await CountAsync(EndingsById, setting.EmployeeAMembership, cancellationToken)).ShouldBe(1);
    }

    private static DateOnly Today() => DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);

    private static DateOnly InAMonth() => Today().AddDays(30);

    private static Uri AssignmentsUri(Guid pharmacy) => new(
        $"/compliance/pharmacies/{pharmacy}/assignments",
        UriKind.Relative);

    private static Uri AssignmentUri(
        Guid pharmacy,
        Guid assignment) => new($"/compliance/pharmacies/{pharmacy}/assignments/{assignment}", UriKind.Relative);

    /// <summary>Asks the endpoint to assign the course to the learners, due in a month.</summary>
    private static Task<HttpResponseMessage> PostAssignmentAsync(
        HttpClient client,
        Guid pharmacy,
        Guid course,
        IReadOnlyList<Guid> learners,
        CancellationToken cancellationToken) =>
        client.PostAsJsonAsync(
            AssignmentsUri(pharmacy),
            new { courseId = course, personIds = learners, dueDate = InAMonth() },
            cancellationToken);

    /// <summary>Assigns the course to the learner through the endpoint, due in a month, and answers the assignment's id.</summary>
    private static async Task<Guid> AssignAsync(
        HttpClient client,
        Guid pharmacy,
        Guid course,
        Guid learner,
        CancellationToken cancellationToken)
    {
        using var response = await PostAssignmentAsync(client, pharmacy, course, [learner], cancellationToken);
        var answer = await AnswerAsync(response, cancellationToken);
        return answer.Assigned.ShouldHaveSingleItem().AssignmentId;
    }

    /// <summary>The answer of an assignment the endpoint accepted (200).</summary>
    private static async Task<AssignmentAnswer> AnswerAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<AssignmentAnswer>(body, JsonSerializerOptions.Web).ShouldNotBeNull();
    }

    private static async Task<AssignmentView> ReadAsync(
        HttpClient client,
        Guid pharmacy,
        Guid assignment,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(AssignmentUri(pharmacy, assignment), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var read = JsonSerializer.Deserialize<AssignmentView>(body, JsonSerializerOptions.Web).ShouldNotBeNull();
        read.Id.ShouldBe(assignment);
        return read;
    }

    private static async Task ShouldBeRefusedAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(status, body);
        var problem = string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<Problem>(
            body,
            JsonSerializerOptions.Web);
        (problem?.Code).ShouldBe(code, $"{(int)response.StatusCode} with body: {body}");
    }

    /// <summary>
    /// Polls until <paramref name="reached"/> holds, and fails the test, saying <paramref name="otherwise"/>, when it does
    /// not within the delivery timeout.
    /// </summary>
    private static async Task UntilAsync(
        Func<CancellationToken, Task<bool>> reached,
        string otherwise,
        CancellationToken cancellationToken) =>
        (await Eventually.UntilAsync(
            reached,
            done => done,
            Broker.DeliveryTimeout,
            PollInterval,
            cancellationToken)).ShouldBeTrue(otherwise);

    private static StartedEvent Started(
        Guid membershipId,
        Guid personId,
        Guid pharmacyId,
        string displayName,
        string jobFunction,
        string role) =>
        new(
            membershipId,
            personId,
            pharmacyId,
            displayName,
            jobFunction,
            role,
            TimeProvider.System.GetUtcNow(),
            NewMetadata());

    private static EndedEvent Ended(
        Guid membershipId,
        Guid personId,
        Guid pharmacyId) =>
        new(membershipId, personId, pharmacyId, TimeProvider.System.GetUtcNow(), NewMetadata());

    private static PublishedEvent Published(Guid courseId)
    {
        IReadOnlyList<SentChapter> chapters =
        [
            new SentChapter(Guid.CreateVersion7(), 1, "Grundlagen", "Text", null, "# Grundlagen", null),
        ];

        return new(courseId, Guid.CreateVersion7(), 1, $"Hygiene {Guid.CreateVersion7()}", 24, chapters, NewMetadata());
    }

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow());

    /// <summary>
    /// A pharmacy of its own in Compliance: developer as its manager, employee-a and employee-b as its employees, each
    /// with a membership id of its own.
    /// </summary>
    private async Task<Setting> PharmacyAsync(CancellationToken cancellationToken)
    {
        var pharmacy = Guid.CreateVersion7();
        var manager = await organisation.SubjectOfAsync("developer");
        var employeeA = await organisation.SubjectOfAsync("employee-a");
        var employeeB = await organisation.SubjectOfAsync("employee-b");
        var setting = new Setting(
            pharmacy,
            manager,
            employeeA,
            employeeB,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());
        await DeliverAsync(
            StartedType,
            Started(
                setting.ManagerMembership,
                manager,
                pharmacy,
                await organisation.NameOfAsync("developer"),
                "Pharmacist",
                "Manager"),
            cancellationToken);
        await DeliverAsync(
            StartedType,
            Started(
                setting.EmployeeAMembership,
                employeeA,
                pharmacy,
                await organisation.NameOfAsync("employee-a"),
                "Pta",
                "Employee"),
            cancellationToken);
        await DeliverAsync(
            StartedType,
            Started(
                setting.EmployeeBMembership,
                employeeB,
                pharmacy,
                await organisation.NameOfAsync("employee-b"),
                "Pka",
                "Employee"),
            cancellationToken);
        return setting;
    }

    /// <summary>A course of its own at version 1.</summary>
    private async Task<Guid> CourseAsync(CancellationToken cancellationToken)
    {
        var course = Published(Guid.CreateVersion7());
        await DeliverAsync(PublishedType, await AnnouncedAsync(course, cancellationToken), cancellationToken);
        return course.CourseId;
    }

    private Task DeliverAsync<T>(
        string type,
        T message,
        CancellationToken cancellationToken) =>
        ComplianceDatabase.DeliverAsync(aspire, type, message, cancellationToken);

    private Task<long> CountAsync(
        string query,
        Guid id,
        CancellationToken cancellationToken) =>
        ComplianceDatabase.CountAsync(aspire, query, id, cancellationToken);

    /// <summary>The envelope's status in Compliance's inbox now, or nothing when the inbox does not hold it.</summary>
    private Task<string?> InboxStatusAsync(
        Guid messageId,
        CancellationToken cancellationToken) =>
        ComplianceDatabase.InboxStatusAsync(aspire, messageId, cancellationToken);

    /// <summary>The backends waiting behind the gate now, directly or behind each other through rows and keys.</summary>
    private Task<long> BlockedAsync(
        PharmacyLock gate,
        CancellationToken cancellationToken) =>
        ComplianceDatabase.CountBlockedAsync(aspire, gate, cancellationToken);

    /// <summary>The version as Editorial announces it in V3 (#547): its fields, and its chapters released by claim check.</summary>
    private Task<CourseVersionClaimChecks.Announcement> AnnouncedAsync(
        PublishedEvent published,
        CancellationToken cancellationToken) =>
        CourseVersionClaimChecks.AnnouncedAsync(
            aspire,
            published.CourseId,
            published.CourseVersionId,
            published.VersionNumber,
            published.Title,
            published.ValidityMonths,
            null,
            published.Chapters,
            published.Metadata.EventIdentifier,
            published.Metadata.OccurredAt,
            cancellationToken);

    private sealed record Setting(
        Guid Pharmacy,
        Guid Manager,
        Guid EmployeeA,
        Guid EmployeeB,
        Guid ManagerMembership,
        Guid EmployeeAMembership,
        Guid EmployeeBMembership);

    private sealed record AssignmentAnswer(
        IReadOnlyList<AssignedLearner> Assigned,
        IReadOnlyList<RefusedLearner> Refused);

    private sealed record AssignedLearner(
        Guid PersonId,
        Guid AssignmentId);

    private sealed record RefusedLearner(
        Guid PersonId,
        string Code,
        string Message);

    private sealed record AssignmentView(
        Guid Id,
        string Status,
        IReadOnlyList<ChangeView> History);

    private sealed record ChangeView(
        string Kind,
        Guid ChangedBy,
        string? Reason);

    private sealed record Problem(string Code);

    private sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    private sealed record StartedEvent(
        Guid MembershipId,
        Guid PersonId,
        Guid PharmacyId,
        string DisplayName,
        string JobFunction,
        string Role,
        DateTimeOffset StartedAt,
        EventMetadata Metadata);

    private sealed record EndedEvent(
        Guid MembershipId,
        Guid PersonId,
        Guid PharmacyId,
        DateTimeOffset EndedAt,
        EventMetadata Metadata);

    private sealed record SentChapter(
        Guid ChapterId,
        int Position,
        string Title,
        string Kind,
        int? VideoDurationSeconds,
        string? Text,
        string? File);

    private sealed record PublishedEvent(
        Guid CourseId,
        Guid CourseVersionId,
        int VersionNumber,
        string Title,
        int ValidityMonths,
        IReadOnlyList<SentChapter> Chapters,
        EventMetadata Metadata);
}
