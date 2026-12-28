using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>
/// #284's rule in its one place (#707): a manager may not move or withdraw an assignment of their own while another
/// manager of the pharmacy can; a sole manager may, and anyone else's assignment asks nothing more.
/// </summary>
public class OwnAssignmentRuleTests
{
    private static readonly DateTimeOffset Monday = new(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly PharmacyIdentifier Pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private static readonly PharmacyIdentifier OtherPharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Manager = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Bea = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());

    private readonly InMemoryMemberStore members = new();
    private readonly FakeTimeProvider time = new(Monday);

    [Fact]
    public async Task A_manager_may_not_manage_their_own_assignment_while_another_manager_can()
    {
        await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Bea, Pharmacy, MembershipRole.Manager);

        var may = await MayManageAsync(AssignedTo(Manager), Manager);

        may.ShouldBeRefused().ShouldBe(AssignmentFailures.OwnAssignment());
    }

    [Fact]
    public async Task A_sole_manager_manages_their_own_assignment()
    {
        await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Anna, Pharmacy, MembershipRole.Employee);

        ((await MayManageAsync(AssignedTo(Manager), Manager)) is Unit).ShouldBeTrue();
    }

    [Fact]
    public async Task A_manager_of_another_pharmacy_is_not_another_manager_here()
    {
        await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Bea, OtherPharmacy, MembershipRole.Manager);

        ((await MayManageAsync(AssignedTo(Manager), Manager)) is Unit).ShouldBeTrue();
    }

    [Fact]
    public async Task Anyone_elses_assignment_asks_nothing_more()
    {
        await ComplianceMembers.StartAsync(members, Manager, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Bea, Pharmacy, MembershipRole.Manager);
        await ComplianceMembers.StartAsync(members, Anna, Pharmacy, MembershipRole.Employee);

        ((await MayManageAsync(AssignedTo(Anna), Manager)) is Unit).ShouldBeTrue();
    }

    private Task<Result<Unit>> MayManageAsync(
        Assignment assignment,
        PersonIdentifier by) =>
        ComplianceAccess.MayManageAsync(members, assignment, by, Pharmacy, TestContext.Current.CancellationToken);

    private Assignment AssignedTo(PersonIdentifier learner) =>
        Assignment.Assign(
            AssignmentIdentifier.New(),
            learner,
            Pharmacy,
            CourseIdentifier.From(Guid.CreateVersion7()),
            DueDate.On(CalendarDate.From(DateOnly.FromDateTime(Monday.Date).AddDays(30))),
            null,
            Manager,
            Timestamp.From(time.GetUtcNow())).ShouldSucceed();
}
