using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Integration.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetAssignment;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListMyAssignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListPharmacyMembers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// Compliance's queries through their handlers and the module's stores, on the compliance service's own migrated
/// database: what they answer for an assignment in every state, and that only the one that shows an assignment's
/// history reads it (#704). Every test has a pharmacy of its own.
/// </summary>
public sealed class ComplianceQueriesTests(ApplicationDatabase database) : IAsyncDisposable
{
    // Monday 2026-11-23, 10:00 in Berlin.
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly Timestamp AssignedAt = At(2026, 10, 1);
    private static readonly DateOnly MidOctober = new(2026, 10, 15);
    private static readonly DateOnly LastFriday = new(2026, 11, 20);
    private static readonly DateOnly InThreeWeeks = new(2026, 12, 15);
    private static readonly DateOnly BeforeChristmas = new(2026, 12, 20);

    private readonly CommandWatch watch = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly List<ComplianceDbContext> contexts = [];
    private readonly PharmacyIdentifier pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier manager = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier anna = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier berta = PersonIdentifier.From(Guid.CreateVersion7());

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_matrix_shows_an_assignment_in_every_state_with_its_dates()
    {
        var team = await SavedTeamAsync();

        var matrix = await MatrixAsync(1);

        matrix.Courses.Select(course => course.Title).ShouldBe(
            ["1 Offen", "2 Läuft", "3 Gesperrt", "4 Überfällig", "5 Erledigt", "6 Verspätet", "7 Wiederholt"]);
        matrix.Members.Items.Select(row => row.Name).ShouldBe(["Anna Arndt", "Berta Braun"]);
        DateOnly completed = new(2026, 11, 2);
        IReadOnlyList<ComplianceMatrixCellDto> annas =
        [
            Cell(team.Open, ComplianceAssignmentState.Open),
            Cell(team.InProgress, ComplianceAssignmentState.InProgress),
            Cell(team.Locked, ComplianceAssignmentState.Locked),
            Cell(team.Overdue, ComplianceAssignmentState.Overdue),
            // The version its certificate was issued for is valid for 12 months, the course's latest one for 24.
            Cell(team.Completed, ComplianceAssignmentState.Completed, completed, new DateOnly(2027, 11, 2)),
            Cell(team.CompletedLate, ComplianceAssignmentState.CompletedLate, completed, new DateOnly(2028, 11, 2)),
            Cell(team.FollowUp, ComplianceAssignmentState.Open, new DateOnly(2026, 10, 10)),
        ];
        matrix.Members.Items[0].Cells.ShouldBe(annas);
        matrix.Members.Items[1].Cells.ShouldBe([Cell(team.Bertas, ComplianceAssignmentState.Overdue)]);
    }

    [Fact]
    public async Task The_matrix_counts_every_row_whatever_the_page()
    {
        await SavedTeamAsync();

        var first = await MatrixAsync(1);
        var second = await MatrixAsync(2);

        second.Members.Items.Select(row => row.Name).ShouldBe(["Mara Manager"]);
        foreach (var matrix in new[] { first, second })
        {
            matrix.Members.TotalCount.ShouldBe(3);
            matrix.Assignments.ShouldBe(8);
            matrix.CompliantAssignments.ShouldBe(6);
            matrix.OverdueAssignments.ShouldBe(2);
            matrix.OpenAssignments.ShouldBe(6);
            matrix.ComplianceRate.ShouldBe(0.75);
        }
    }

    [Fact]
    public async Task A_learners_active_assignments_are_listed_overdue_first_then_by_due_date_and_title()
    {
        var team = await SavedTeamAsync();

        var first = await MineAsync(1);
        var second = await MineAsync(2);

        IReadOnlyList<PagedResult<ComplianceMyAssignmentDto>> pages = [first, second];
        DateOnly aYearAfterItsCompletion = new(2027, 10, 10);
        var rows = pages.SelectMany(page => page.Items);
        rows.Select(row => (row.AssignmentId, row.CourseTitle, row.State, row.DueDate)).ShouldBe(
        [
            (team.Overdue.Id.Value, "4 Überfällig", ComplianceAssignmentState.Overdue, LastFriday),
            (team.InProgress.Id.Value, "2 Läuft", ComplianceAssignmentState.InProgress, InThreeWeeks),
            (team.Locked.Id.Value, "3 Gesperrt", ComplianceAssignmentState.Locked, InThreeWeeks),
            (team.Open.Id.Value, "1 Offen", ComplianceAssignmentState.Open, BeforeChristmas),
            (team.FollowUp.Id.Value, "7 Wiederholt", ComplianceAssignmentState.Open, aYearAfterItsCompletion),
        ]);
        pages.Select(page => page.Items.Count).ShouldBe([3, 2]);
        pages.ShouldAllBe(page => page.TotalCount == 5);
        first.Items.Select(row => row.ContinuesSession).ShouldBe([false, true, false]);
        first.Items.Select(row => row.ThumbnailUrl is not null).ShouldBe([false, false, true]);
        first.Items.ShouldAllBe(row => row.Description == "Die aktuelle Fassung.");
    }

    [Fact]
    public async Task An_assignment_is_read_with_its_history_as_its_aggregate_maps()
    {
        var team = await SavedTeamAsync();
        watch.Commands.Clear();

        var changed = await AssignmentAsync(team.Open);
        var completed = await AssignmentAsync(team.Completed);
        var cancelled = await AssignmentAsync(team.Cancelled);

        ColumnsRead().ShouldContain("history");
        changed.History.ShouldHaveSingleItem().Reason.ShouldBe("Urlaub");
        cancelled.History.ShouldHaveSingleItem().Kind.ShouldBe(ComplianceAssignmentChangeKind.Cancelled);
        ShouldBeTheSame(changed, team.Open.ToDto());
        ShouldBeTheSame(completed, team.Completed.ToDto());
        ShouldBeTheSame(cancelled, team.Cancelled.ToDto());
    }

    [Fact]
    public async Task The_active_members_are_listed_by_name_as_their_latest_change_left_them()
    {
        await SavedTeamAsync();

        var first = await MembersAsync(1);
        var second = await MembersAsync(2);

        IReadOnlyList<ComplianceMemberDto> expected =
        [
            new ComplianceMemberDto(anna.Value, "Anna Arndt", ComplianceJobFunction.Pta),
            new ComplianceMemberDto(berta.Value, "Berta Braun", ComplianceJobFunction.Pka),
            new ComplianceMemberDto(manager.Value, "Mara Manager", ComplianceJobFunction.Pharmacist),
        ];
        first.Items.ShouldBe(expected.Take(2));
        second.Items.ShouldBe(expected.Skip(2));
        (first.TotalCount, second.TotalCount).ShouldBe((3, 3));
    }

    [Fact]
    public async Task The_matrix_never_reads_an_assignments_history()
    {
        await SavedTeamAsync();
        watch.Commands.Clear();

        await MatrixAsync(1);

        ColumnsRead().ShouldContain("assignments");
        ColumnsRead().ShouldNotContain("history");
    }

    [Fact]
    public async Task A_learners_own_list_never_reads_an_assignments_history()
    {
        await SavedTeamAsync();
        watch.Commands.Clear();

        await MineAsync(1);

        ColumnsRead().ShouldContain("assignments");
        ColumnsRead().ShouldNotContain("history");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var context in contexts)
        {
            await context.DisposeAsync();
        }
    }

    /// <summary>By their JSON: a record compares its lists by reference.</summary>
    private static void ShouldBeTheSame<TDto>(
        TDto read,
        TDto expected) =>
        JsonSerializer.Serialize(read).ShouldBe(JsonSerializer.Serialize(expected));

    /// <summary>Noon UTC on that day.</summary>
    private static Timestamp At(
        int year,
        int month,
        int day) =>
        Timestamp.From(new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero));

    private static Page PageOf(int value) =>
        Page.TryFrom(value, out var page) ? page : throw new InvalidOperationException($"{value} is not a page.");

    private static PageSize SizeOf(int value) =>
        PageSize.TryFrom(value, out var size) ? size : throw new InvalidOperationException($"{value} is no page size.");

    private static ComplianceMatrixCellDto Cell(
        Assignment assignment,
        ComplianceAssignmentState state,
        DateOnly? lastCompletedOn = null,
        DateOnly? validUntil = null) =>
        new(
            assignment.Course.Value,
            assignment.Id.Value,
            state,
            assignment.DueDate.Value,
            lastCompletedOn,
            validUntil);

    /// <summary>Every name and keyword the commands hold, on its own.</summary>
    private HashSet<string> ColumnsRead() =>
        [.. watch.Commands.SelectMany(command => command.Split(' ', ',', '.', '(', ')', '\n', '\r'))];

    private async Task<ComplianceMatrixDto> MatrixAsync(int page)
    {
        var context = NewContext();
        var handler = new GetComplianceMatrixHandler(
            Members(context),
            new AssignmentStore(context),
            new CourseVersionStore(context),
            new LearnerProgressStore(context),
            time);
        var query = new GetComplianceMatrix(pharmacy, manager, null, PageOf(page), SizeOf(2));
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private async Task<PagedResult<ComplianceMyAssignmentDto>> MineAsync(int page)
    {
        var context = NewContext();
        var handler = new ListMyAssignmentsHandler(
            Members(context),
            new AssignmentStore(context),
            new CourseVersionStore(context),
            new LearnerProgressStore(context),
            new FakeBlobUrls(time),
            time);
        var query = new ListMyAssignments(anna, pharmacy, PageOf(page), SizeOf(3));
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private async Task<ComplianceAssignmentDto> AssignmentAsync(Assignment assignment)
    {
        var context = NewContext();
        var handler = new GetAssignmentHandler(Members(context), new AssignmentStore(context));
        var query = new GetAssignment(pharmacy, assignment.Id, manager);
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private async Task<PagedResult<ComplianceMemberDto>> MembersAsync(int page)
    {
        var handler = new ListPharmacyMembersHandler(Members(NewContext()));
        var query = new ListPharmacyMembers(pharmacy, manager, null, PageOf(page), SizeOf(2));
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    /// <summary>
    /// Mara, who manages the pharmacy, Berta with one overdue assignment, someone who left, and Anna with an assignment
    /// in every state, each of a course of its own.
    /// </summary>
    private async Task<Team> SavedTeamAsync()
    {
        await SaveMembersAsync();

        var open = Assigned(anna, (await CourseAsync("1 Offen")).Id, InThreeWeeks);
        var holiday = ChangeReason.From("Urlaub");
        (open.ChangeDueDate(DueDate.From(BeforeChristmas), manager, holiday, At(2026, 10, 2)) is Unit).ShouldBeTrue();

        var running = await CourseAsync("2 Läuft");
        var inProgress = Assigned(anna, running.Id, InThreeWeeks);
        inProgress.MarkStarted(At(2026, 11, 3));
        var session = LearningSessionIdentifier.From(Guid.CreateVersion7());

        var pictured = await CourseAsync("3 Gesperrt");
        var locked = Assigned(anna, pictured.Id, InThreeWeeks);
        locked.MarkStarted(At(2026, 11, 3));
        locked.MarkLocked(At(2026, 11, 4));

        var overdue = Assigned(anna, (await CourseAsync("4 Überfällig")).Id, LastFriday);

        var certified = await CourseAsync("5 Erledigt");
        var completed = Assigned(anna, certified.Id, InThreeWeeks);
        var certificate = CertificateIdentifier.From(Guid.CreateVersion7());
        (completed.Complete(certificate, At(2026, 11, 2)) is Unit).ShouldBeTrue();

        // Without a copy of its certificate.
        var completedLate = Assigned(anna, (await CourseAsync("6 Verspätet")).Id, MidOctober);
        (completedLate.Complete(
            CertificateIdentifier.From(Guid.CreateVersion7()),
            At(2026, 11, 2)) is Unit).ShouldBeTrue();

        var first = Assigned(anna, (await CourseAsync("7 Wiederholt")).Id, MidOctober);
        (first.Complete(CertificateIdentifier.From(Guid.CreateVersion7()), At(2026, 10, 10)) is Unit).ShouldBeTrue();
        var followUp = first.FollowUp(AssignmentIdentifier.New(), At(2026, 10, 11)).ShouldNotBeNull();

        var cancelled = Assigned(anna, (await CourseAsync("8 Storniert")).Id, InThreeWeeks);
        var mistaken = ChangeReason.From("Versehentlich zugewiesen");
        (cancelled.Cancel(manager, mistaken, At(2026, 10, 2)) is Unit).ShouldBeTrue();

        var bertas = Assigned(berta, open.Course, LastFriday);
        bertas.MarkStarted(At(2026, 11, 3));

        await SaveAsync(
            open,
            inProgress,
            locked,
            overdue,
            completed,
            completedLate,
            first,
            followUp,
            cancelled,
            bertas,
            LearningSessionStart.Of(session, anna, running.Id, running.First, At(2026, 11, 3)),
            IssuedCertificate.Of(certificate, anna, certified.Id, certified.First, At(2026, 11, 2)),
            CourseVersionThumbnail.Of(pictured.Latest, ThumbnailType.Png));
        return new Team(open, inProgress, locked, overdue, completed, completedLate, followUp, cancelled, bertas);
    }

    /// <summary>Berta started as a trainee under another name and was changed since.</summary>
    private async Task SaveMembersAsync()
    {
        var marasMembership = MembershipIdentifier.From(Guid.CreateVersion7());
        var annasMembership = MembershipIdentifier.From(Guid.CreateVersion7());
        var bertasMembership = MembershipIdentifier.From(Guid.CreateVersion7());
        var gone = PersonIdentifier.From(Guid.CreateVersion7());
        var left = MembershipIdentifier.From(Guid.CreateVersion7());
        await SaveAsync(
            Started(marasMembership, manager, "Mara Manager", JobFunction.Pharmacist, MembershipRole.Manager),
            Started(annasMembership, anna, "Anna Arndt", JobFunction.Pta, MembershipRole.Employee),
            Started(bertasMembership, berta, "Zoe Braun", JobFunction.Trainee, MembershipRole.Employee),
            MembershipChange.Of(
                bertasMembership,
                berta,
                pharmacy,
                MembershipVersion.From(2),
                MemberName.From("Berta Braun"),
                JobFunction.Pka,
                MembershipRole.Employee),
            Started(left, gone, "Carla Christ", JobFunction.Pta, MembershipRole.Employee),
            MembershipEnding.Of(left, gone, pharmacy));
    }

    private Member Started(
        MembershipIdentifier membership,
        PersonIdentifier person,
        string name,
        JobFunction jobFunction,
        MembershipRole role) =>
        Member.Started(membership, person, pharmacy, MemberName.From(name), jobFunction, role);

    /// <summary>A course of two versions: the first valid for 12 months under an old title, the latest for 24 under this one.</summary>
    private async Task<Course> CourseAsync(string title)
    {
        var course = CourseIdentifier.From(Guid.CreateVersion7());
        var first = CourseVersionIdentifier.From(Guid.CreateVersion7());
        var latest = CourseVersionIdentifier.From(Guid.CreateVersion7());
        await SaveAsync(
            CourseVersion.Published(
                first,
                course,
                VersionNumber.From(1),
                CourseTitle.From($"{title} (alt)"),
                ValidityMonths.From(12)),
            CourseVersion.Published(
                latest,
                course,
                VersionNumber.From(2),
                CourseTitle.From(title),
                ValidityMonths.From(24),
                CourseDescription.From("Die aktuelle Fassung.")));
        return new Course(course, first, latest);
    }

    /// <summary>A yearly assignment of the course to the learner on 2026-10-01.</summary>
    private Assignment Assigned(
        PersonIdentifier learner,
        CourseIdentifier course,
        DateOnly dueDate) =>
        Assignment.Assign(
            AssignmentIdentifier.New(),
            learner,
            pharmacy,
            course,
            DueDate.From(dueDate),
            RecurrenceInterval.Yearly,
            manager,
            AssignedAt).ShouldSucceed();

    private async Task SaveAsync(params object[] entities)
    {
        await using var context = NewContext();
        context.AddRange(entities);
        await context.SaveChangesAsync(CancellationToken);
    }

    private static MemberStore Members(ComplianceDbContext context) => new(context, NullLogger<MemberStore>.Instance);

    private ComplianceDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ComplianceDbContext>()
            .UseNpgsql(database.ServiceDatabases["compliance"])
            .AddInterceptors(watch)
            .Options;
        var context = new ComplianceDbContext(options, NoReactions.Dependencies());
        contexts.Add(context);
        return context;
    }

    private sealed record Course(
        CourseIdentifier Id,
        CourseVersionIdentifier First,
        CourseVersionIdentifier Latest);

    /// <summary>The assignments as they were saved; all but Berta's are Anna's.</summary>
    private sealed record Team(
        Assignment Open,
        Assignment InProgress,
        Assignment Locked,
        Assignment Overdue,
        Assignment Completed,
        Assignment CompletedLate,
        Assignment FollowUp,
        Assignment Cancelled,
        Assignment Bertas);
}
