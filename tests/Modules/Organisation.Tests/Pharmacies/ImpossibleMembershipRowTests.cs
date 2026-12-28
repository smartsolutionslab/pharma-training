using System.Diagnostics;
using System.Reflection;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// A membership row without what its status needs, which the Domain never writes and only a hand edit leaves: a command
/// on it throws and names what is missing, and the pharmacy's other memberships go on working.
/// </summary>
public class ImpossibleMembershipRowTests
{
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly Timestamp Now = TestPharmacies.RegisteredAt.PlusDays(1);

    [Theory]
    [InlineData("Email")]
    [InlineData("InvitationExpiresAt")]
    public void An_invitation_without_its_address_or_expiry_throws(string missing)
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = TestPharmacies.Invite(pharmacy, "anna@example.org");
        Clear(pharmacy.Membership(invitation), missing);
        var token = InvitationToken.From(new string('a', 64));

        var thrown = Should.Throw<UnreachableException>(() => pharmacy.IssueInvitationLink(invitation, token, Now));

        thrown.Message.ShouldBe($"Membership {invitation.Value} is Invited but holds no {missing}.");
    }

    [Theory]
    [InlineData("Person")]
    [InlineData("Name")]
    [InlineData("Email")]
    [InlineData("StartedAt")]
    public void An_active_membership_without_what_every_member_has_throws(string missing)
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var member = TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        Clear(pharmacy.Membership(member), missing);

        var thrown = Should.Throw<UnreachableException>(() => pharmacy.EndMembership(member, Now));

        thrown.Message.ShouldBe($"Membership {member.Value} is Active but holds no {missing}.");
    }

    [Fact]
    public void The_other_memberships_of_its_pharmacy_go_on_working()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        Clear(pharmacy.Membership(TestPharmacies.Invite(pharmacy, "broken@example.org")), "InvitationExpiresAt");
        var other = PersonIdentifier.From(Guid.CreateVersion7());
        Clear(pharmacy.Membership(TestPharmacies.AddMember(pharmacy, other, MembershipRole.Employee)), "Person");

        var member = TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        (pharmacy.ChangeMembership(member, JobFunction.Pta, MembershipRole.Manager) is Unit).ShouldBeTrue();
        (pharmacy.ReleaseForErasure(Anna, [], Now) is Unit).ShouldBeTrue();

        pharmacy.ForgetPerson(Anna, []).ShouldBeEmpty();
        pharmacy.Membership(member).Status.ShouldBe(MembershipStatus.Ended);
    }

    private static void Clear(
        Membership membership,
        string column) =>
        typeof(Membership)
            .GetProperty(column, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .ShouldNotBeNull()
            .SetValue(membership, null);
}
