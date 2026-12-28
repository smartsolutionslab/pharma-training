using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.CancelAssignment;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.ChangeAssignmentDueDate;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests;

/// <summary>
/// What Compliance's log tells an operator afterwards: a course assigned, an assignment cancelled, moved to another due
/// date, completed or followed up. Each is one entry at Information with ids and counts only, never a person's id,
/// written once its commit is done; a refusal, a change that changes nothing, a second delivery and a lost race write
/// none.
/// </summary>
public class ComplianceBusinessEventsTests
{
    private const string Completed =
        "Assignment {Assignment} in pharmacy {Pharmacy} is completed by certificate {Certificate}.";

    private static readonly DateTimeOffset Monday = new(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly PharmacyIdentifier Pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private static readonly CourseIdentifier Hygiene = CourseIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Manager = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Stranger = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly DueDate EndOfMarch = DueDate.From(new DateOnly(2027, 3, 31));
    private static readonly DueDate EndOfApril = DueDate.From(new DateOnly(2027, 4, 30));

    private readonly FakeTimeProvider time = new(Monday);
    private readonly InMemoryMemberStore members = new();
    private readonly InMemoryCourseVersionStore courses = new();
    private readonly InMemoryAssignmentStore assignments = new();
    private readonly InMemoryLearnerProgressStore progress = new();
    private readonly FakeLogCollector log = new();

    [Fact]
    public async Task An_assigned_course_is_one_entry_with_how_many_were_assigned_and_refused()
    {
        await SeedAsync();

        (await AssignAsync(Anna, Manager, Stranger)).ShouldSucceed();

        var entry = OnlyEntry(
            "Course {Course} is assigned to {Assigned} members of pharmacy {Pharmacy}; {Refused} are refused.");
        entry.GetStructuredStateValue("Course").ShouldBe(Hygiene.Value.ToString());
        entry.GetStructuredStateValue("Assigned").ShouldBe("2");
        entry.GetStructuredStateValue("Pharmacy").ShouldBe(Pharmacy.Value.ToString());
        entry.GetStructuredStateValue("Refused").ShouldBe("1");
    }

    [Fact]
    public async Task Assigning_nobody_is_not_logged()
    {
        await SeedAsync();

        (await AssignAsync(Stranger)).ShouldSucceed().Refused.Count.ShouldBe(1);

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cancelled_assignment_is_logged_and_cancelling_it_again_is_not()
    {
        var assignment = await AssignedAsync();

        (await CancelAsync(assignment)).ShouldSucceed();
        (await CancelAsync(assignment)).ShouldSucceed();

        ShouldTell("Assignment {Assignment} in pharmacy {Pharmacy} is cancelled.", assignment);
    }

    [Fact]
    public async Task A_changed_due_date_is_logged_and_the_same_one_again_is_not()
    {
        var assignment = await AssignedAsync();

        (await MoveAsync(assignment)).ShouldSucceed();
        (await MoveAsync(assignment)).ShouldSucceed();

        ShouldTell("The due date of assignment {Assignment} in pharmacy {Pharmacy} is changed.", assignment);
    }

    [Fact]
    public async Task A_completed_assignment_is_logged_once_with_its_certificate()
    {
        var assignment = await AssignedAsync();
        var issued = Issued();

        await CompleteAsync(issued);
        await CompleteAsync(issued);

        ShouldTell(Completed, assignment)
            .GetStructuredStateValue("Certificate").ShouldBe(issued.CertificateId.ToString());
    }

    [Fact]
    public async Task A_certificate_that_completes_nothing_is_not_logged()
    {
        await CompleteAsync(Issued());

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_follow_up_is_logged_once_with_the_assignment_it_follows()
    {
        var completed = await AssignedAsync();
        await CompleteAsync(Issued());
        log.Clear();

        await FollowUpAsync(completed);
        await FollowUpAsync(completed);

        var followUp = assignments.Stored.Single(stored => stored.Follows == completed.Id);
        ShouldTell(
            "Assignment {Assignment} in pharmacy {Pharmacy} is the follow-up of assignment {Completed}.",
            followUp).GetStructuredStateValue("Completed").ShouldBe(completed.Id.Value.ToString());
    }

    [Fact]
    public async Task A_change_that_lost_the_race_is_not_logged()
    {
        await SeedAsync();
        assignments.LoseNextCommit();
        (await AssignAsync(Anna)).ShouldBeRefused().Code.ShouldBe("compliance.assignments-changed");
        var assignment = Stored();
        assignments.LoseNextCommit();
        (await MoveAsync(assignment)).ShouldBeRefused().Code.ShouldBe("compliance.assignments-changed");
        assignments.LoseNextCommit();
        (await CancelAsync(assignment)).ShouldBeRefused().Code.ShouldBe("compliance.assignments-changed");

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_the_id_of_a_person()
    {
        await SeedAsync();
        (await AssignAsync(Anna, Stranger)).ShouldSucceed();
        var first = assignments.Stored.ShouldHaveSingleItem();
        (await MoveAsync(first)).ShouldSucceed();
        await CompleteAsync(Issued());
        await FollowUpAsync(first);
        (await CancelAsync(assignments.Stored.Single(stored => stored.Follows == first.Id))).ShouldSucceed();

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(5);
        string[] persons = [Manager.Value.ToString(), Anna.Value.ToString(), Stranger.Value.ToString()];
        foreach (var entry in entries)
        {
            persons.ShouldAllBe(person => !entry.Message.Contains(person, StringComparison.OrdinalIgnoreCase));
            entry.StructuredState.ShouldNotBeNull().ShouldAllBe(value => !persons.Contains(value.Value));
        }
    }

    private static CertificateIssuedV1 Issued() =>
        CertificateEvents.Issued(Anna.Value, Hygiene.Value, Monday.AddDays(2));

    private async Task SeedAsync()
    {
        await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Anna, Pharmacy, MembershipRole.Employee);
        courses.Add(CourseVersion.Published(
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            Hygiene,
            VersionNumber.From(1),
            CourseTitle.From("Hygiene in der Apotheke"),
            ValidityMonths.From(24)));
        await courses.CommitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The members of the pharmacy and a yearly assignment of Anna's there.</summary>
    private async Task<Assignment> AssignedAsync()
    {
        await SeedAsync();
        return Stored();
    }

    private Assignment Stored()
    {
        var assignment = Assignment.Assign(
            AssignmentIdentifier.New(),
            Anna,
            Pharmacy,
            Hygiene,
            EndOfMarch,
            RecurrenceInterval.Yearly,
            Manager,
            Timestamp.From(Monday)).ShouldSucceed();
        assignments.Stored.Add(assignment);
        return assignment;
    }

    private Task<Result<ComplianceCourseAssignmentDto>> AssignAsync(params PersonIdentifier[] learners)
    {
        var assign = new AssignCourse(
            Pharmacy,
            Hygiene,
            learners,
            EndOfMarch,
            RecurrenceInterval.Yearly,
            Manager);
        return new AssignCourseHandler(
            members,
            courses,
            assignments,
            assignments,
            time,
            new FakeLogger<AssignCourseHandler>(log)).HandleAsync(assign, TestContext.Current.CancellationToken);
    }

    private Task<Result<Unit>> CancelAsync(Assignment assignment) =>
        new CancelAssignmentHandler(
            members,
            assignments,
            assignments,
            time,
            new FakeLogger<CancelAssignmentHandler>(log)).HandleAsync(
            new CancelAssignment(Pharmacy, assignment.Id, Manager),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> MoveAsync(Assignment assignment)
    {
        var move = new ChangeAssignmentDueDate(Pharmacy, assignment.Id, EndOfApril, null, Manager);
        return new ChangeAssignmentDueDateHandler(
            members,
            assignments,
            assignments,
            time,
            new FakeLogger<ChangeAssignmentDueDateHandler>(log)).HandleAsync(
            move,
            TestContext.Current.CancellationToken);
    }

    private Task CompleteAsync(CertificateIssuedV1 issued) =>
        new CertificateIssuedV1Consumer(
            assignments,
            progress,
            assignments,
            new FakeLogger<CertificateIssuedV1Consumer>(log)).HandleAsync(
            issued,
            TestContext.Current.CancellationToken);

    private Task FollowUpAsync(Assignment completed)
    {
        time.SetUtcNow(Monday.AddDays(3));
        var requested = new AssignmentFollowUpRequestedV1(completed.Id.Value)
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), Monday.AddDays(2)),
        };
        return new AssignmentFollowUpRequestedV1Consumer(
            assignments,
            members,
            assignments,
            time,
            new FakeLogger<AssignmentFollowUpRequestedV1Consumer>(log)).HandleAsync(
            requested,
            TestContext.Current.CancellationToken);
    }

    private FakeLogRecord ShouldTell(
        string template,
        Assignment assignment)
    {
        var entry = OnlyEntry(template);
        entry.GetStructuredStateValue("Assignment").ShouldBe(assignment.Id.Value.ToString());
        entry.GetStructuredStateValue("Pharmacy").ShouldBe(Pharmacy.Value.ToString());
        return entry;
    }

    private FakeLogRecord OnlyEntry(string template)
    {
        var entry = log.GetSnapshot().ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        return entry;
    }
}
