using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>
/// A manager assigns a course to several members of their pharmacy at once (D8): each learner is assigned or refused by
/// name, and what is assigned is saved and announced in one commit. Members and courses are seeded through their
/// stores and committed before the act; the assignment store is the unit of work the handler commits.
/// </summary>
public class AssignCourseTests
{
    private static readonly DateTimeOffset Monday = new(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly PharmacyIdentifier Pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private static readonly CourseIdentifier Hygiene = CourseIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Manager = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Ben = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly DueDate EndOfMarch = DueDate.From(new DateOnly(2027, 3, 31));

    private readonly FakeTimeProvider time = new(Monday);
    private readonly InMemoryMemberStore members = new();
    private readonly InMemoryCourseVersionStore courses = new();
    private readonly InMemoryAssignmentStore assignments;

    // The assignment store records its reads in the member store's call log, so a test sees the order of both.
    public AssignCourseTests() => assignments = new InMemoryAssignmentStore(members.MembershipCalls);

    [Fact]
    public async Task A_manager_assigns_a_course_to_several_members_and_each_is_announced()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben]);

        var answer = result.ShouldSucceed();
        answer.Refused.ShouldBeEmpty();
        answer.Assigned.Select(learner => learner.PersonId).ShouldBe([Anna.Value, Ben.Value]);
        answer.Assigned.Select(learner => learner.AssignmentId).Distinct().Count().ShouldBe(2);
        assignments.Stored.Count.ShouldBe(2);
        foreach (var stored in assignments.Stored)
        {
            stored.Status.ShouldBe(AssignmentStatus.Open);
            stored.Pharmacy.ShouldBe(Pharmacy);
            stored.Course.ShouldBe(Hygiene);
            stored.DueDate.ShouldBe(EndOfMarch);
            stored.Recurrence.ShouldBeNull();
            stored.AssignedBy.ShouldBe(Manager);
            stored.AssignedAt.ShouldBe(Timestamp.From(Monday));
            answer.Assigned.ShouldContain(learner => learner.PersonId == stored.Learner.Value && learner.AssignmentId == stored.Id.Value);
        }

        var announced = assignments.Published.Select(published => published.ShouldBeOfType<CourseAssignedV1>()).ToList();
        announced.Count.ShouldBe(2);
        foreach (var assigned in answer.Assigned)
        {
            var announcement = announced.Single(each => each.AssignmentId == assigned.AssignmentId);
            announcement.PersonId.ShouldBe(assigned.PersonId);
            announcement.PharmacyId.ShouldBe(Pharmacy.Value);
            announcement.CourseId.ShouldBe(Hygiene.Value);
            announcement.DueDate.ShouldBe(EndOfMarch.Value);
        }

        assignments.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_recurrence_is_kept_on_every_assignment()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben], recurrence: RecurrenceInterval.Yearly);

        result.ShouldSucceed().Assigned.Count.ShouldBe(2);
        assignments.Stored.Select(stored => stored.Recurrence).ShouldBe([RecurrenceInterval.Yearly, RecurrenceInterval.Yearly]);
    }

    [Fact]
    public async Task A_member_who_already_has_an_active_assignment_for_the_course_is_refused_by_name_and_the_others_are_assigned()
    {
        await SeedAsync();
        await AssignAsync([Anna]);

        var result = await AssignAsync([Anna, Ben]);

        var answer = result.ShouldSucceed();
        answer.Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Ben.Value);
        var refused = answer.Refused.ShouldHaveSingleItem();
        refused.PersonId.ShouldBe(Anna.Value);
        refused.Code.ShouldBe("compliance.assignment-already-active");
        refused.Message.ShouldNotBeNullOrWhiteSpace();
        assignments.Stored.Count(stored => stored.Learner == Anna).ShouldBe(1);
        assignments.Published.Count.ShouldBe(2);
        assignments.Commits.ShouldBe(2);
    }

    [Fact]
    public async Task An_assignment_of_another_course_or_in_another_pharmacy_does_not_stop_a_new_one()
    {
        await SeedAsync();
        var otherCourse = CourseIdentifier.From(Guid.CreateVersion7());
        await SeedCourseAsync(otherCourse, 1);
        await AssignAsync([Anna], course: otherCourse);

        var result = await AssignAsync([Anna]);

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
        result.ShouldSucceed().Refused.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_completed_or_cancelled_assignment_does_not_stop_a_new_one()
    {
        await SeedAsync();
        await AssignAsync([Anna, Ben]);
        var anna = assignments.Stored.Single(stored => stored.Learner == Anna);
        var ben = assignments.Stored.Single(stored => stored.Learner == Ben);
        (anna.Complete(
            CertificateIdentifier.From(Guid.CreateVersion7()),
            Timestamp.From(Monday.AddDays(1))) is Unit).ShouldBeTrue();
        (ben.Cancel(Manager, ChangeReason.From("Versehen"), Timestamp.From(Monday.AddDays(1))) is Unit).ShouldBeTrue();

        var result = await AssignAsync([Anna, Ben]);

        result.ShouldSucceed().Assigned.Select(learner => learner.PersonId).ShouldBe([Anna.Value, Ben.Value]);
        result.ShouldSucceed().Refused.ShouldBeEmpty();
        assignments.Stored.Count(stored => stored.Status == AssignmentStatus.Open).ShouldBe(2);
    }

    [Fact]
    public async Task A_person_who_is_no_active_member_of_the_pharmacy_is_refused_by_name()
    {
        await SeedAsync();
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());
        var leaver = PersonIdentifier.From(Guid.CreateVersion7());
        var ended = await ComplianceMembers.StartAsync(members, leaver, Pharmacy, MembershipRole.Employee);
        await ComplianceMembers.EndAsync(members, ended, leaver, Pharmacy);
        var elsewhere = PersonIdentifier.From(Guid.CreateVersion7());
        await ComplianceMembers.StartAsync(
            members,
            elsewhere,
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Employee);

        var result = await AssignAsync([stranger, Anna, leaver, elsewhere]);

        var answer = result.ShouldSucceed();
        answer.Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
        answer.Refused.Select(refused => refused.PersonId).ShouldBe([stranger.Value, leaver.Value, elsewhere.Value]);
        answer.Refused.ShouldAllBe(refused => refused.Code == "compliance.learner-not-a-member");
        assignments.Stored.ShouldHaveSingleItem().Learner.ShouldBe(Anna);
    }

    [Fact]
    public async Task A_person_named_twice_is_assigned_once()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben, Anna]);

        result.ShouldSucceed().Assigned.Select(learner => learner.PersonId).ShouldBe([Anna.Value, Ben.Value]);
        result.ShouldSucceed().Refused.ShouldBeEmpty();
        assignments.Stored.Count.ShouldBe(2);
        assignments.Published.Count.ShouldBe(2);
    }

    [Fact]
    public async Task When_every_learner_is_refused_nothing_is_committed_and_the_answer_says_why()
    {
        await SeedAsync();
        await AssignAsync([Anna]);
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());

        var result = await AssignAsync([Anna, stranger]);

        var answer = result.ShouldSucceed();
        answer.Assigned.ShouldBeEmpty();
        answer.Refused.Select(refused => (refused.PersonId, refused.Code)).ShouldBe(
        [
            (Anna.Value, "compliance.assignment-already-active"),
            (stranger.Value, "compliance.learner-not-a-member"),
        ]);
        assignments.Commits.ShouldBe(1);
        assignments.Published.Count.ShouldBe(1);
    }

    /// <summary>The due date is the request's, not a learner's: it is checked once, whoever is in the list.</summary>
    [Fact]
    public async Task A_due_date_in_the_past_is_refused_whoever_is_in_the_list()
    {
        await SeedAsync();
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());

        var result = await AssignAsync([stranger], dueDate: DueDate.From(new DateOnly(2027, 2, 28)));

        (result is ApiError).ShouldBeTrue("a past due date was accepted because no learner reached the aggregate");
        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("compliance.due-date-in-the-past");
        error.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        assignments.Commits.ShouldBe(0);
    }

    /// <summary>A due date more than ten years ahead is the caller's mistake, and its recurrences could never be computed.</summary>
    [Fact]
    public async Task A_due_date_more_than_ten_years_ahead_is_refused()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna], dueDate: DueDate.From(new DateOnly(2037, 3, 2)));

        (result is ApiError).ShouldBeTrue("a due date more than ten years ahead was accepted");
        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("compliance.due-date-too-far");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_due_date_exactly_ten_years_ahead_is_accepted()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna], dueDate: DueDate.From(new DateOnly(2037, 3, 1)));

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
    }

    [Fact]
    public async Task An_employee_may_not_assign()
    {
        await SeedAsync();

        var result = await AssignAsync([Ben], by: Anna);

        result.ShouldBeRefused().Code.ShouldBe("compliance.capability-missing");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        assignments.Stored.ShouldBeEmpty();
        assignments.Published.ShouldBeEmpty();
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_demoted_manager_may_no_longer_assign()
    {
        var manager = await SeedAsync();
        await ComplianceMembers.ChangeAsync(members, manager, Manager, Pharmacy, 2, MembershipRole.Employee);

        var result = await AssignAsync([Anna]);

        result.ShouldBeRefused().Code.ShouldBe("compliance.capability-missing");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        assignments.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_promoted_employee_may_assign()
    {
        await SeedAsync();
        var anna = MembershipOf(Anna);
        await ComplianceMembers.ChangeAsync(members, anna, Anna, Pharmacy, 2, MembershipRole.Manager);

        var result = await AssignAsync([Ben], by: Anna);

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Ben.Value);
        assignments.Stored.ShouldHaveSingleItem().AssignedBy.ShouldBe(Anna);
    }

    [Fact]
    public async Task A_stranger_is_told_the_pharmacy_does_not_exist()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna], by: PersonIdentifier.From(Guid.CreateVersion7()));

        result.ShouldBeRefused().Code.ShouldBe("compliance.pharmacy-not-found");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_manager_of_another_pharmacy_is_told_the_pharmacy_does_not_exist()
    {
        await SeedAsync();
        var otherManager = PersonIdentifier.From(Guid.CreateVersion7());
        await ComplianceMembers.StartAsync(
            members,
            otherManager,
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Manager);

        var result = await AssignAsync([Anna], by: otherManager);

        result.ShouldBeRefused().Code.ShouldBe("compliance.pharmacy-not-found");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        assignments.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_course_compliance_has_not_received_is_not_found()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna], course: CourseIdentifier.From(Guid.CreateVersion7()));

        result.ShouldBeRefused().Code.ShouldBe("compliance.course-not-found");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        assignments.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_course_whose_highest_version_is_retired_is_refused()
    {
        await SeedAsync();
        var second = await SeedCourseAsync(Hygiene, 2);
        await RetireAsync(second, Hygiene);

        var result = await AssignAsync([Anna]);

        result.ShouldBeRefused().Code.ShouldBe("compliance.course-retired");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        assignments.Stored.ShouldBeEmpty();
        assignments.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_course_whose_older_version_is_retired_is_assigned()
    {
        var first = await SeedCourseAsync(Hygiene, 1);
        await SeedMembersAsync();
        await SeedCourseAsync(Hygiene, 2);
        await RetireAsync(first, Hygiene);

        var result = await AssignAsync([Anna]);

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
    }

    [Fact]
    public async Task A_due_date_in_the_past_refuses_the_whole_request()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben], dueDate: DueDate.From(new DateOnly(2027, 2, 28)));

        result.ShouldBeRefused().Code.ShouldBe("compliance.due-date-in-the-past");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        assignments.Stored.ShouldBeEmpty();
        assignments.Published.ShouldBeEmpty();
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_due_date_of_today_in_germany_is_accepted()
    {
        await SeedAsync();
        time.SetUtcNow(new DateTimeOffset(2027, 3, 1, 23, 30, 0, TimeSpan.Zero));

        var result = await AssignAsync([Anna], dueDate: DueDate.From(new DateOnly(2027, 3, 2)));

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
        var dateTimeOffset = new DateTimeOffset(
            2027,
            3,
            1,
            23,
            30,
            0,
            TimeSpan.Zero);
        assignments.Stored.ShouldHaveSingleItem().AssignedAt.ShouldBe(Timestamp.From(dateTimeOffset));
    }

    [Fact]
    public async Task No_learners_are_refused()
    {
        await SeedAsync();

        var result = await AssignAsync([]);

        result.ShouldBeRefused().Code.ShouldBe("compliance.no-learners");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.BadRequest);
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task More_than_a_hundred_learners_are_refused()
    {
        await SeedAsync();
        List<PersonIdentifier> learners = [.. Enumerable.Range(
            0,
            AssignCourse.MaximumLearners + 1).Select(_ => PersonIdentifier.From(Guid.CreateVersion7()))];

        var result = await AssignAsync(learners);

        result.ShouldBeRefused().Code.ShouldBe("compliance.too-many-learners");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.BadRequest);
        assignments.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_hundred_distinct_learners_are_not_too_many_even_when_one_is_named_twice()
    {
        await SeedAsync();
        List<PersonIdentifier> learners = [.. Enumerable.Range(
            0,
            AssignCourse.MaximumLearners - 1).Select(_ => PersonIdentifier.From(Guid.CreateVersion7())), Anna, Anna];

        var result = await AssignAsync(learners);

        result.ShouldSucceed().Assigned.ShouldHaveSingleItem().PersonId.ShouldBe(Anna.Value);
        result.ShouldSucceed().Refused.Count.ShouldBe(AssignCourse.MaximumLearners - 1);
    }

    [Fact]
    public void At_most_a_hundred_learners_are_assigned_at_once()
    {
        AssignCourse.MaximumLearners.ShouldBe(100);
    }

    [Fact]
    public async Task A_save_that_lost_a_race_is_refused_and_announces_nothing()
    {
        await SeedAsync();
        assignments.LoseNextCommit();

        var result = await AssignAsync([Anna, Ben]);

        result.ShouldBeRefused().Code.ShouldBe("compliance.assignments-changed");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        assignments.Stored.ShouldBeEmpty();
        assignments.Published.ShouldBeEmpty();
    }

    /// <summary>
    /// An assignment and the end of a learner's membership in the pharmacy wait for each other (docs/adr/0065): the
    /// handler holds each learner there, once, before it reads who is a member, so an ending either committed before and
    /// is read, or waits until the assignment is saved and then cancels it.
    /// </summary>
    [Fact]
    public async Task The_learners_are_held_in_the_pharmacy_before_their_memberships_are_read()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben, Anna]);

        (result is ComplianceCourseAssignmentDto).ShouldBeTrue();
        members.HeldMemberships.ShouldBe([(Pharmacy, Anna), (Pharmacy, Ben)], ignoreOrder: true);
        var calls = members.MembershipCalls;
        calls.ShouldContain("active-members");
        calls.IndexOf("hold").ShouldBeLessThan(
            calls.IndexOf("active-members"),
            $"the learners were held after their memberships were read: {string.Join(", ", calls)}");
    }

    /// <summary>
    /// The read of who already has an active assignment of the course comes after the hold too (#678's review): a
    /// follow-up or a membership's end that holds a learner first has committed by then, so the handler decides on what
    /// it left, never on what it was about to change (docs/adr/0065).
    /// </summary>
    [Fact]
    public async Task The_learners_are_held_in_the_pharmacy_before_their_active_assignments_of_the_course_are_read()
    {
        await SeedAsync();

        var result = await AssignAsync([Anna, Ben]);

        (result is ComplianceCourseAssignmentDto).ShouldBeTrue();
        var calls = members.MembershipCalls;
        calls.ShouldContain("active-learners");
        calls.IndexOf("hold").ShouldBeLessThan(
            calls.IndexOf("active-learners"),
            $"the learners' active assignments were read before they were held: {string.Join(", ", calls)}");
    }

    /// <summary>A hold the membership's end keeps past the lock timeout is a lost race: 409, try again (docs/adr/0002).</summary>
    [Fact]
    public async Task A_hold_past_the_lock_timeout_answers_concurrent_save_and_saves_nothing()
    {
        await SeedAsync();
        members.HoldsTimeOut = true;

        var result = await AssignAsync([Anna]);

        (result is ApiError).ShouldBeTrue("the learner was assigned although holding them in the pharmacy timed out");
        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("compliance.concurrent-save");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        assignments.Stored.ShouldBeEmpty();
        assignments.Published.ShouldBeEmpty();
        assignments.Commits.ShouldBe(0);
    }

    /// <summary>The capability is checked first (docs/adr/0003): a caller who may not assign holds nobody.</summary>
    [Fact]
    public async Task Nothing_is_held_for_a_caller_who_may_not_assign()
    {
        await SeedAsync();

        var result = await AssignAsync([Ben], by: Anna);

        result.ShouldBeRefused().Code.ShouldBe("compliance.capability-missing");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        members.HeldMemberships.ShouldBeEmpty();
    }

    /// <summary>The manager, Anna and Ben as members of the pharmacy, and the course at version 1; answers the manager's membership.</summary>
    private async Task<MembershipIdentifier> SeedAsync()
    {
        var manager = await SeedMembersAsync();
        await SeedCourseAsync(Hygiene, 1);
        return manager;
    }

    private async Task<MembershipIdentifier> SeedMembersAsync()
    {
        var manager = await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Anna, Pharmacy, MembershipRole.Employee);
        await ComplianceMembers.StartAsync(members, Ben, Pharmacy, MembershipRole.Employee);
        return manager;
    }

    private async Task<CourseVersionIdentifier> SeedCourseAsync(
        CourseIdentifier course,
        int number)
    {
        var version = CourseVersionIdentifier.From(Guid.CreateVersion7());
        courses.Add(CourseVersion.Published(
            version,
            course,
            VersionNumber.From(number),
            CourseTitle.From("Hygiene in der Apotheke"),
            ValidityMonths.From(24)));
        await courses.CommitAsync(TestContext.Current.CancellationToken);
        return version;
    }

    private async Task RetireAsync(
        CourseVersionIdentifier version,
        CourseIdentifier course)
    {
        courses.Add(CourseVersionRetirement.Of(version, course));
        await courses.CommitAsync(TestContext.Current.CancellationToken);
    }

    private MembershipIdentifier MembershipOf(PersonIdentifier person) =>
        members.Members.Single(member => member.Person == person && member.Pharmacy == Pharmacy).Id;

    private Task<Result<ComplianceCourseAssignmentDto>> AssignAsync(
        IReadOnlyList<PersonIdentifier> learners,
        PersonIdentifier? by = null,
        CourseIdentifier? course = null,
        DueDate? dueDate = null,
        RecurrenceInterval? recurrence = null) =>
        new AssignCourseHandler(
            members,
            courses,
            assignments,
            assignments,
            time,
            NullLogger<AssignCourseHandler>.Instance).HandleAsync(
            new AssignCourse(Pharmacy, course ?? Hygiene, learners, dueDate ?? EndOfMarch, recurrence, by ?? Manager),
            TestContext.Current.CancellationToken);
}
