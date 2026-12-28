using System.Security.Cryptography;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// A pharmacy releases a person for erasure (#115): it ends their active membership, unless they are its last active
/// manager, and revokes the open invitations to their addresses; later it forgets the name and address of every closed
/// membership of theirs, and skips one that is open again. It does so only where the person is or was a member, and it
/// never touches another person's membership, even one holding the same address (#513, owner decision A).
/// </summary>
public class ErasePersonTests
{
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly Timestamp Now = TestPharmacies.RegisteredAt.PlusDays(3);

    [Fact]
    public void Releasing_the_last_active_manager_is_refused_and_changes_nothing()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var founder = TestPharmacies.FounderOf(pharmacy);
        var ownerAddress = pharmacy.Membership(founder).Active().Email;
        var invitation = TestPharmacies.Invite(pharmacy, "second-address@example.org");
        pharmacy.ClearDomainEvents();

        var refused = pharmacy.ReleaseForErasure(
            Owner,
            [ownerAddress, EmailAddress.From("second-address@example.org")],
            Now);

        (refused is ErasureReleaseError).ShouldBeTrue();
        refused.ShouldBeRefused().Value.ShouldBeOfType<LastManagerCannotLeave>();
        pharmacy.Membership(founder).Status.ShouldBe(MembershipStatus.Active);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited, "a refusal revokes nothing either");
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Releasing_a_manager_while_another_remains_ends_the_membership()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Manager);
        pharmacy.ClearDomainEvents();

        var released = pharmacy.ReleaseForErasure(person, [pharmacy.Membership(membership).Active().Email], Now);

        (released is Unit).ShouldBeTrue();
        pharmacy.Membership(membership).Status.ShouldBe(MembershipStatus.Ended);
        pharmacy.Membership(TestPharmacies.FounderOf(pharmacy)).Status.ShouldBe(MembershipStatus.Active);
    }

    [Fact]
    public void Releasing_ends_the_active_membership_and_raises_MembershipEnded()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.ClearDomainEvents();

        var released = pharmacy.ReleaseForErasure(person, [pharmacy.Membership(membership).Active().Email], Now);

        (released is Unit).ShouldBeTrue();
        released.ShouldSucceed().ShouldBe(Unit.Value);
        var ended = pharmacy.Membership(membership);
        ended.Status.ShouldBe(MembershipStatus.Ended);
        ended.Ended().EndedAt.ShouldBe(Now);
        pharmacy.DomainEvents.OfType<MembershipEnded>().ShouldHaveSingleItem()
            .ShouldBe(new MembershipEnded(pharmacy.Id, membership, person, Now));
    }

    [Fact]
    public void Releasing_revokes_open_invitations_to_the_addresses_and_clears_their_links()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        // #513: the pharmacy acts only where the person is or was a member.
        var former = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        (pharmacy.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        var toPerson = TestPharmacies.Invite(pharmacy, "erased@example.org");
        (pharmacy.IssueInvitationLink(toPerson, Token(), TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        var toSomeoneElse = TestPharmacies.Invite(pharmacy, "someone-else@example.org");
        pharmacy.ClearDomainEvents();

        var released = pharmacy.ReleaseForErasure(person, [EmailAddress.From("erased@example.org")], Now);

        (released is Unit).ShouldBeTrue();
        var revoked = pharmacy.Membership(toPerson);
        revoked.Status.ShouldBe(MembershipStatus.Revoked);
        revoked.InvitationLinks.ShouldBeEmpty();
        pharmacy.Membership(toSomeoneElse).Status.ShouldBe(MembershipStatus.Invited);
        pharmacy.DomainEvents.OfType<InvitationRevoked>().ShouldHaveSingleItem().ShouldBe(new InvitationRevoked(
            pharmacy.Id,
            toPerson));
        pharmacy.DomainEvents.OfType<MembershipEnded>().ShouldBeEmpty();
    }

    [Fact]
    public void Releasing_a_person_with_no_membership_here_changes_nothing()
    {
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var member = TestPharmacies.AddMember(
            pharmacy,
            PersonIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Employee);
        var invitation = TestPharmacies.Invite(pharmacy, "someone-else@example.org");
        var toStranger = TestPharmacies.Invite(pharmacy, "stranger@example.org");
        pharmacy.ClearDomainEvents();

        var released = pharmacy.ReleaseForErasure(stranger, [EmailAddress.From("stranger@example.org")], Now);

        (released is Unit).ShouldBeTrue();
        pharmacy.Membership(member).Status.ShouldBe(MembershipStatus.Active);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
        pharmacy.Membership(toStranger).Status.ShouldBe(
            MembershipStatus.Invited,
            "the person never belonged here, so the invitation to their address is not theirs to revoke (#513)");
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Releasing_in_a_pharmacy_the_person_never_belonged_to_leaves_invitations_to_their_addresses_open()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var shared = EmailAddress.From("shared-inbox@example.org");
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = TestPharmacies.Invite(pharmacy, shared.Value);
        var token = Token();
        (pharmacy.IssueInvitationLink(invitation, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var released = pharmacy.ReleaseForErasure(person, [shared], Now);

        (released is Unit).ShouldBeTrue();
        var open = pharmacy.Membership(invitation);
        open.Status.ShouldBe(
            MembershipStatus.Invited,
            "a shared mailbox's invitation in a pharmacy the person never belonged to stays open");
        open.Invited().Email.ShouldBe(shared);
        open.InvitationLinks.ShouldHaveSingleItem().Hash.ShouldBe(InvitationTokenHash.Of(token));
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Forgetting_clears_name_and_address_of_ended_and_revoked_memberships()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee, name: "Erika Erased");
        var address = pharmacy.Membership(membership).Active().Email;
        var other = TestPharmacies.AddMember(
            pharmacy,
            PersonIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Employee,
            name: "Karl Kept");
        var invitation = TestPharmacies.Invite(pharmacy, "erika.second@example.org");
        (pharmacy.ReleaseForErasure(
            person,
            [address, EmailAddress.From("erika.second@example.org")],
            Now) is Unit).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var skipped = pharmacy.ForgetPerson(person, [address, EmailAddress.From("erika.second@example.org")]);

        skipped.ShouldBeEmpty();
        var ended = pharmacy.Membership(membership);
        ended.Status.ShouldBe(MembershipStatus.Ended);
        ended.Ended().Name.ShouldBeNull();
        ended.Ended().Email.ShouldBeNull();
        ended.Ended().Person.ShouldBe(person, "the PersonIdentifier stays behind as the pseudonym");
        var revoked = pharmacy.Membership(invitation);
        revoked.Status.ShouldBe(MembershipStatus.Revoked);
        revoked.Revoked().Email.ShouldBeNull();
        pharmacy.Membership(other).Active().Name.ShouldBe(DisplayName.From("Karl Kept"));
        pharmacy.Membership(other).Active().Email.ShouldNotBeNull();
        pharmacy.Membership(TestPharmacies.FounderOf(pharmacy)).Active().Email.ShouldNotBeNull();
    }

    [Fact]
    public void Forgetting_skips_a_membership_that_is_still_open()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee, name: "Erika Erased");
        var address = pharmacy.Membership(membership).Active().Email;
        (pharmacy.ReleaseForErasure(person, [address], Now) is Unit).ShouldBeTrue();
        var reinvited = TestPharmacies.Invite(pharmacy, address.Value, Now);
        pharmacy.ClearDomainEvents();

        var skipped = pharmacy.ForgetPerson(person, [address]);

        skipped.ShouldBe([reinvited]);
        pharmacy.Membership(reinvited).Status.ShouldBe(MembershipStatus.Invited);
        pharmacy.Membership(reinvited).Invited().Email.ShouldBe(address);
        pharmacy.Membership(membership).Ended().Name.ShouldBeNull();
        pharmacy.Membership(membership).Ended().Email.ShouldBeNull();
    }

    [Fact]
    public void Forgetting_skips_an_active_membership_of_the_person()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee, name: "Erika Erased");
        var address = pharmacy.Membership(membership).Active().Email;

        var skipped = pharmacy.ForgetPerson(person, [address]);

        skipped.ShouldBe([membership]);
        pharmacy.Membership(membership).Active().Name.ShouldBe(DisplayName.From("Erika Erased"));
        pharmacy.Membership(membership).Active().Email.ShouldBe(address);
    }

    [Fact]
    public void Forgetting_leaves_another_persons_membership_that_held_the_address_untouched()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var other = PersonIdentifier.From(Guid.CreateVersion7());
        var address = EmailAddress.From("shared-inbox@example.org");
        var pharmacy = TestPharmacies.Register(Owner);
        var personsMembership = AcceptAs(pharmacy, person, address, "Erika Erased");
        (pharmacy.EndMembership(personsMembership, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        var othersMembership = AcceptAs(pharmacy, other, address, "Quentin Other");
        (pharmacy.EndMembership(othersMembership, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var skipped = pharmacy.ForgetPerson(person, [address]);

        skipped.ShouldBeEmpty();
        var others = pharmacy.Membership(othersMembership);
        others.Ended().Name.ShouldBe(
            DisplayName.From("Quentin Other"),
            "another person's name is not the erased person's data");
        others.Ended().Person.ShouldBe(other);
        others.Ended().Email.ShouldBe(
            address,
            "another person's membership is never touched, even one holding the same address (#513)");
        pharmacy.Membership(personsMembership).Ended().Name.ShouldBeNull();
        pharmacy.Membership(personsMembership).Ended().Email.ShouldBeNull();
    }

    [Fact]
    public void Forgetting_in_a_pharmacy_the_person_never_belonged_to_changes_nothing()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var address = EmailAddress.From("shared-inbox@example.org");
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = TestPharmacies.Invite(pharmacy, address.Value);
        (pharmacy.RevokeInvitation(invitation) is Unit).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var skipped = pharmacy.ForgetPerson(person, [address]);

        skipped.ShouldBeEmpty();
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Revoked);
        pharmacy.Membership(invitation).Revoked().Email.ShouldBe(
            address,
            "the person never belonged here, so the revoked invitation is not theirs to forget (#513)");
    }

    /// <summary>Invites the address and lets the person accept with it, so they are an active member holding that address.</summary>
    private static MembershipIdentifier AcceptAs(
        Pharmacy pharmacy,
        PersonIdentifier person,
        EmailAddress address,
        string name)
    {
        var token = Token();
        var membership = MembershipIdentifier.New();
        (pharmacy.Invite(
            membership,
            address,
            JobFunction.Pta,
            MembershipRole.Employee,
            TestPharmacies.RegisteredAt,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(membership, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        (pharmacy.AcceptInvitation(
            token,
            person,
            DisplayName.From(name),
            address,
            TestPharmacies.RegisteredAt) is Unit).ShouldBeTrue();
        return membership;
    }

    private static InvitationToken Token() => InvitationToken.From(RandomNumberGenerator.GetHexString(64));
}
