using System.Security.Cryptography;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>The reference tests of the Pharmacy aggregate (docs/domain/reference/tests/PharmacyTests.cs).</summary>
public class PharmacyTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly EmailAddress AnnaMail = EmailAddress.From("anna@example.org");

    [Fact]
    public void The_founder_is_the_first_active_manager()
    {
        var pharmacy = Register();

        var founder = pharmacy.Memberships.ShouldHaveSingleItem();
        founder.Status.ShouldBe(MembershipStatus.Active);
        founder.Role.ShouldBe(MembershipRole.Manager);
        pharmacy.DomainEvents.OfType<MembershipStarted>().ShouldHaveSingleItem();
    }

    [Fact]
    public void An_address_is_invited_only_once()
    {
        var pharmacy = Register();
        Invite(pharmacy, AnnaMail);

        pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ANNA@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            Now,
            InvitationMailLimits.Default)
            .ShouldBeRefused().Value.ShouldBeOfType<AlreadyMemberOrInvited>();
    }

    [Fact]
    public void Accepting_activates_the_membership_with_the_name_from_keycloak_and_burns_the_link()
    {
        var pharmacy = Register();
        var token = Token();
        var membership = Invite(pharmacy, AnnaMail, token);
        var anna = pharmacy.Memberships.Single(m => m.Id == membership);
        anna.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);

        (pharmacy.AcceptInvitation(
            token,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now.PlusDays(2)) is Unit).ShouldBeTrue();

        anna.Status.ShouldBe(MembershipStatus.Active);
        anna.Active().Name.ShouldBe(DisplayName.From("Anna Berger"));
        anna.InvitationLinks.ShouldBeEmpty();
        pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), AnnaMail, Now.PlusDays(2))
            .ShouldBeRefused().Value.ShouldBeOfType<InvitationNotFound>();
    }

    [Fact]
    public void An_invitation_keeps_only_the_hash_of_its_token()
    {
        var pharmacy = Register();
        var token = Token();
        var membership = Invite(pharmacy, AnnaMail, token);

        pharmacy.Memberships.Single(m => m.Id == membership).InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
    }

    [Fact]
    public void Neither_the_token_nor_the_invitation_prints_the_secret()
    {
        var pharmacy = Register();
        var token = Token();
        Invite(pharmacy, AnnaMail, token);

        token.ToString().ShouldNotContain(token.Value);
        pharmacy.DomainEvents.OfType<MemberInvited>().ShouldHaveSingleItem().ToString().ShouldNotContain(token.Value);
    }

    [Fact]
    public void An_invitation_runs_out_after_14_days()
    {
        var pharmacy = Register();
        var token = Token();
        Invite(pharmacy, AnnaMail, token);

        pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), AnnaMail, Now.PlusDays(15))
            .ShouldBeRefused().Value.ShouldBeOfType<InvitationExpired>();
    }

    [Fact]
    public void A_renewed_invitation_works_with_the_new_link_only()
    {
        var pharmacy = Register();
        var old = Token();
        var membership = Invite(pharmacy, AnnaMail, old);
        var fresh = Token();

        pharmacy.RenewInvitation(membership, Now.PlusDays(20), InvitationMailLimits.Default);
        (pharmacy.IssueInvitationLink(membership, fresh, Now.PlusDays(20)) is Timestamp).ShouldBeTrue();

        pharmacy.Memberships.Single(m => m.Id == membership).InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(fresh)]);
        pharmacy.AcceptInvitation(
            old,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now.PlusDays(21)).ShouldBeRefused().Value.ShouldBeOfType<InvitationNotFound>();
        (pharmacy.AcceptInvitation(
            fresh,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now.PlusDays(21)) is Unit).ShouldBeTrue();
    }

    [Fact]
    public void A_revoked_invitation_keeps_no_hash_and_its_link_is_refused()
    {
        var pharmacy = Register();
        var token = Token();
        var membership = Invite(pharmacy, AnnaMail, token);
        var revoked = pharmacy.Memberships.Single(m => m.Id == membership);
        revoked.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);

        (pharmacy.RevokeInvitation(membership) is Unit).ShouldBeTrue();

        revoked.InvitationLinks.ShouldBeEmpty();
        pharmacy.AcceptInvitation(
            token,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now).ShouldBeRefused().Value.ShouldBeOfType<InvitationNotFound>();
    }

    [Fact]
    public void A_link_forwarded_to_someone_else_is_refused()
    {
        var pharmacy = Register();
        var token = Token();
        Invite(pharmacy, AnnaMail, token);

        pharmacy.AcceptInvitation(
            token,
            Anna,
            DisplayName.From("Bert Klein"),
            EmailAddress.From("bert@example.org"),
            Now)
            .ShouldBeRefused().Value.ShouldBeOfType<InvitationForAnotherAddress>();
    }

    [Fact]
    public void An_invitation_is_accepted_up_to_the_instant_it_runs_out_and_not_one_tick_later()
    {
        var expiresAt = Now.PlusDays(Pharmacy.InvitationValidityDays);
        var late = Register();
        var lateToken = Token();
        Invite(late, AnnaMail, lateToken);
        var onTime = Register();
        var onTimeToken = Token();
        Invite(onTime, AnnaMail, onTimeToken);

        late.AcceptInvitation(
            lateToken,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Timestamp.From(expiresAt.Value.AddTicks(1)))
            .ShouldBeRefused().Value.ShouldBeOfType<InvitationExpired>();
        (onTime.AcceptInvitation(
            onTimeToken,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            expiresAt) is Unit).ShouldBeTrue();
    }

    [Fact]
    public void A_person_already_active_under_another_address_cannot_accept_and_the_invitation_stays_open()
    {
        var pharmacy = Register();
        var firstToken = Token();
        Accepted(pharmacy, Invite(pharmacy, AnnaMail, firstToken), firstToken);
        var token = Token();
        var privateMail = EmailAddress.From("anna.private@example.org");
        var second = Invite(pharmacy, privateMail, token);
        pharmacy.ClearDomainEvents();

        pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), privateMail, Now)
            .ShouldBeRefused().Value.ShouldBeOfType<PersonAlreadyMember>();

        var open = pharmacy.Memberships.Single(m => m.Id == second);
        open.Status.ShouldBe(MembershipStatus.Invited);
        open.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void A_person_active_in_another_pharmacy_accepts_here_too()
    {
        var first = Register();
        var firstToken = Token();
        var firstMembership = Invite(first, AnnaMail, firstToken);
        (first.AcceptInvitation(
            firstToken,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now) is Unit).ShouldBeTrue();
        var second = Register();
        var secondToken = Token();
        var secondMembership = Invite(second, AnnaMail, secondToken);

        (second.AcceptInvitation(
            secondToken,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            Now) is Unit).ShouldBeTrue();

        first.Memberships.Single(m => m.Id == firstMembership).Status.ShouldBe(MembershipStatus.Active);
        first.Memberships.Single(m => m.Id == firstMembership).Active().Person.ShouldBe(Anna);
        second.Memberships.Single(m => m.Id == secondMembership).Status.ShouldBe(MembershipStatus.Active);
        second.Memberships.Single(m => m.Id == secondMembership).Active().Person.ShouldBe(Anna);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("expired")]
    [InlineData("forwarded")]
    [InlineData("already-member")]
    public void A_refused_accept_raises_nothing_and_changes_nothing(string why)
    {
        var pharmacy = Register();
        var token = Token();
        var membership = Invite(pharmacy, AnnaMail, token);
        var person = why == "already-member" ? Owner : Anna;
        var email = why == "forwarded" ? EmailAddress.From("bert@example.org") : AnnaMail;
        var now = why == "expired" ? Now.PlusDays(15) : Now;
        var presented = why == "unknown" ? Token() : token;
        pharmacy.ClearDomainEvents();

        (pharmacy.AcceptInvitation(
            presented,
            person,
            DisplayName.From("Anna Berger"),
            email,
            now) is AcceptInvitationError).ShouldBeTrue();

        pharmacy.DomainEvents.ShouldBeEmpty();
        var open = pharmacy.Memberships.Single(m => m.Id == membership);
        open.Status.ShouldBe(MembershipStatus.Invited);
        open.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        open.Person().ShouldBeNull();
        open.Name().ShouldBeNull();
        (open.State is InvitedMembership).ShouldBeTrue();
        open.Invited().ExpiresAt.ShouldBe(Now.PlusDays(Pharmacy.InvitationValidityDays));
    }

    [Fact]
    public void The_last_manager_can_neither_leave_nor_step_down()
    {
        var pharmacy = Register();
        var founder = pharmacy.Memberships.Single().Id;

        pharmacy.EndMembership(founder, Now).ShouldBeRefused().Value.ShouldBeOfType<LastManagerCannotLeave>();
        pharmacy.ChangeMembership(
            founder,
            JobFunction.Pharmacist,
            MembershipRole.Employee).ShouldBeRefused().Value.ShouldBeOfType<LastManagerCannotLeave>();
    }

    [Fact]
    public void A_manager_may_leave_once_there_is_a_second_one()
    {
        var pharmacy = Register();
        var founder = pharmacy.Memberships.Single().Id;
        var token = Token();
        Invite(pharmacy, AnnaMail, token, MembershipRole.Manager);
        pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), AnnaMail, Now);

        (pharmacy.EndMembership(founder, Now) is Unit).ShouldBeTrue();

        pharmacy.DomainEvents.OfType<MembershipEnded>().ShouldHaveSingleItem().Person.ShouldBe(Owner);
    }

    [Fact]
    public void A_person_who_left_can_be_invited_again()
    {
        var pharmacy = Register();
        var token = Token();
        var first = Invite(pharmacy, AnnaMail, token);
        pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), AnnaMail, Now);
        pharmacy.EndMembership(first, Now);

        (pharmacy.Invite(
            MembershipIdentifier.New(),
            AnnaMail,
            JobFunction.Pta,
            MembershipRole.Employee,
            Now,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
    }

    [Fact]
    public void Issuing_a_link_stores_the_hash_of_its_token_and_answers_the_expiry()
    {
        var pharmacy = Register();
        var membership = Invite(pharmacy, AnnaMail);
        pharmacy.ClearDomainEvents();
        var token = Token();

        var issued = pharmacy.IssueInvitationLink(membership, token, Later(1));

        (issued is Timestamp).ShouldBeTrue();
        issued.ShouldSucceed().ShouldBe(Now.PlusDays(14));
        pharmacy.Memberships.Single(m => m.Id == membership).InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        var raised = pharmacy.DomainEvents.OfType<InvitationLinkIssued>().SingleOrDefault();
        raised.ShouldNotBeNull("no InvitationLinkIssued raised");
        raised.Pharmacy.ShouldBe(pharmacy.Id);
        raised.Membership.ShouldBe(membership);
    }

    /// <summary>
    /// A link issued again for the same invitation version joins the one before, and each opens the invitation: the
    /// invitee may hold either mail. A renewal clears both.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Every_link_issued_for_one_version_works(int accepted)
    {
        var pharmacy = Register();
        var membership = Invite(pharmacy, AnnaMail);
        InvitationToken[] links = [Token(), Token()];

        (pharmacy.IssueInvitationLink(membership, links[0], Later(1)) is Timestamp).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(membership, links[1], Later(2)) is Timestamp).ShouldBeTrue();

        pharmacy.Memberships.Single(m => m.Id == membership).InvitationLinks.Select(link => link.Hash)
            .ShouldBe([InvitationTokenHash.Of(links[0]), InvitationTokenHash.Of(links[1])]);
        (pharmacy.AcceptInvitation(links[accepted], Anna, DisplayName.From("Anna Berger"), AnnaMail, Later(3)) is Unit)
            .ShouldBeTrue($"link {accepted + 1} of 2 issued for one version does not open the invitation");
    }

    [Fact]
    public void A_renewal_clears_every_link_issued_for_the_version_before()
    {
        var pharmacy = Register();
        var membership = Invite(pharmacy, AnnaMail);
        InvitationToken[] links = [Token(), Token()];
        (pharmacy.IssueInvitationLink(membership, links[0], Later(1)) is Timestamp).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(membership, links[1], Later(2)) is Timestamp).ShouldBeTrue();

        (pharmacy.RenewInvitation(membership, Later(10), InvitationMailLimits.Default) is Unit).ShouldBeTrue();

        var renewed = pharmacy.Memberships.Single(m => m.Id == membership);
        renewed.InvitationLinks.ShouldBeEmpty();
        renewed.InvitationVersion.ShouldBe(InvitationVersion.From(2));
        foreach (var link in links)
        {
            pharmacy.AcceptInvitation(
                link,
                Anna,
                DisplayName.From("Anna Berger"),
                AnnaMail,
                Later(11)).ShouldBeRefused().Value.ShouldBeOfType<InvitationNotFound>();
        }
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("accepted")]
    [InlineData("founder")]
    [InlineData("unknown")]
    public void A_link_is_issued_only_for_an_open_invitation(string which)
    {
        var pharmacy = Register();
        var token = Token();
        var invited = Invite(pharmacy, AnnaMail, token);
        var membership = which switch
        {
            "revoked" => Revoked(pharmacy, invited),
            "accepted" => Accepted(pharmacy, invited, token),
            "founder" => pharmacy.Memberships[0].Id,
            _ => MembershipIdentifier.New(),
        };
        List<(MembershipIdentifier Membership, InvitationTokenHash Hash)> before = [.. pharmacy.Memberships.SelectMany(
            m => m.InvitationLinks,
            (m, link) => (m.Id, link.Hash))];
        pharmacy.ClearDomainEvents();

        var issued = pharmacy.IssueInvitationLink(membership, Token(), Later(1));

        (issued is IssueInvitationLinkError).ShouldBeTrue($"a link was issued for the {which} membership: should be NoOpenInvitation but was SuccessOutcome");
        issued.ShouldBeRefused().Value.ShouldBeOfType<NoOpenInvitation>();
        pharmacy.Memberships.SelectMany(m => m.InvitationLinks, (m, link) => (m.Id, link.Hash)).ShouldBe(before);
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void No_link_is_issued_for_an_invitation_that_has_run_out()
    {
        var pharmacy = Register();
        var token = Token();
        var membership = Invite(pharmacy, AnnaMail, token);
        var expiresAt = Now.PlusDays(14);
        pharmacy.ClearDomainEvents();

        var issued = pharmacy.IssueInvitationLink(membership, Token(), Timestamp.From(expiresAt.Value.AddTicks(1)));

        (issued is IssueInvitationLinkError).ShouldBeTrue("a link was issued for an invitation that had run out: should be InvitationExpired but was SuccessOutcome");
        issued.ShouldBeRefused().Value.ShouldBeOfType<InvitationExpired>();
        pharmacy.Memberships.Single(m => m.Id == membership).InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void InvitationLinkIssued_carries_no_token()
    {
        typeof(InvitationLinkIssued).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal)
            .ShouldBe(["Membership", "Pharmacy"]);
    }

    [Fact]
    public void An_invitation_holds_no_link_until_its_mail_issues_one()
    {
        var pharmacy = Register();
        var membership = MembershipIdentifier.New();

        (pharmacy.Invite(
            membership,
            AnnaMail,
            JobFunction.Pta,
            MembershipRole.Employee,
            Now,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();

        var invited = pharmacy.Memberships.Single(m => m.Id == membership);
        invited.InvitationLinks.ShouldBeEmpty();
        invited.Invited().ExpiresAt.ShouldBe(Now.PlusDays(14));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void A_renewal_kills_the_old_link_at_once_and_runs_14_days_from_the_renewal(int daysLater)
    {
        var pharmacy = Register();
        var membership = MembershipIdentifier.New();
        (pharmacy.Invite(
            membership,
            AnnaMail,
            JobFunction.Pta,
            MembershipRole.Employee,
            Now,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        var first = Token();
        (pharmacy.IssueInvitationLink(membership, first, Later(1)) is Timestamp).ShouldBeTrue();
        var later = Now.PlusDays(daysLater);

        (pharmacy.RenewInvitation(membership, later, InvitationMailLimits.Default) is Unit).ShouldBeTrue();

        var renewed = pharmacy.Memberships.Single(m => m.Id == membership);
        renewed.InvitationLinks.ShouldBeEmpty();
        renewed.Invited().ExpiresAt.ShouldBe(later.PlusDays(14));
        pharmacy.AcceptInvitation(
            first,
            Anna,
            DisplayName.From("Anna Berger"),
            AnnaMail,
            later).ShouldBeRefused().Value.ShouldBeOfType<InvitationNotFound>();
    }

    [Fact]
    public void MemberInvited_carries_no_token_address_or_name()
    {
        var properties = typeof(MemberInvited).GetProperties().Select(property => property.Name).ToList();

        properties.ShouldBe(
            ["Pharmacy", "Membership", "ExpiresAt"],
            ignoreOrder: true,
            $"MemberInvited has properties {string.Join(", ", properties)}");
    }

    [Fact]
    public void Only_a_manager_may_assign_courses()
    {
        MembershipRole.Manager.Grants(Capability.AssignCourses).ShouldBeTrue();
        MembershipRole.Employee.Grants(Capability.AssignCourses).ShouldBeFalse();
    }

    [Fact]
    public void A_founder_and_an_accepted_member_start_at_version_one()
    {
        var pharmacy = Register();
        var token = Token();
        var anna = Accepted(pharmacy, Invite(pharmacy, AnnaMail, token), token);

        pharmacy.Memberships[0].Version.ShouldBe(MembershipVersion.First);
        pharmacy.Memberships.Single(m => m.Id == anna).Version.ShouldBe(MembershipVersion.First);
    }

    [Fact]
    public void Each_change_moves_the_membership_version_on_by_one()
    {
        var pharmacy = Register();
        var token = Token();
        var anna = Accepted(pharmacy, Invite(pharmacy, AnnaMail, token), token);

        (pharmacy.ChangeMembership(anna, JobFunction.Pka, MembershipRole.Employee) is Unit).ShouldBeTrue();
        pharmacy.Memberships.Single(m => m.Id == anna).Version.ShouldBe(MembershipVersion.From(2));
        (pharmacy.ChangeMembership(anna, JobFunction.Pka, MembershipRole.Manager) is Unit).ShouldBeTrue();

        pharmacy.Memberships.Single(m => m.Id == anna).Version.ShouldBe(MembershipVersion.From(3));
        var changes = pharmacy.DomainEvents.OfType<MembershipChanged>().ToList();
        changes.Count.ShouldBe(2);
        changes[0].Version.ShouldBe(MembershipVersion.From(2));
        var expected = new MembershipChanged(
            pharmacy.Id,
            anna,
            Anna,
            DisplayName.From("Anna Berger"),
            JobFunction.Pka,
            MembershipRole.Manager,
            MembershipVersion.From(3));
        changes[1].ShouldBe(expected);
    }

    [Fact]
    public void A_change_to_the_values_a_membership_already_has_keeps_its_version()
    {
        var pharmacy = Register();
        var token = Token();
        var anna = Accepted(pharmacy, Invite(pharmacy, AnnaMail, token), token);

        (pharmacy.ChangeMembership(anna, JobFunction.Pta, MembershipRole.Employee) is Unit).ShouldBeTrue();

        pharmacy.DomainEvents.OfType<MembershipChanged>().ShouldBeEmpty();
        pharmacy.Memberships.Single(m => m.Id == anna).Version.ShouldBe(MembershipVersion.First);
    }

    private static Pharmacy Register() =>
        Pharmacy.Register(
            PharmacyIdentifier.New(),
            PharmacyName.From("Stadt-Apotheke Schwarzenfeld"),
            MembershipIdentifier.New(),
            Owner,
            DisplayName.From("Inhaberin"),
            EmailAddress.From("chefin@example.org"),
            JobFunction.Pharmacist,
            Now);

    /// <summary>Invites the address; with a token, its mail has issued that link too.</summary>
    private static MembershipIdentifier Invite(
        Pharmacy pharmacy,
        EmailAddress email,
        InvitationToken? token = null,
        MembershipRole role = MembershipRole.Employee)
    {
        var membership = pharmacy.Invite(
            MembershipIdentifier.New(),
            email,
            JobFunction.Pta,
            role,
            Now,
            InvitationMailLimits.Default).ShouldSucceed();
        if (token is not null)
        {
            (pharmacy.IssueInvitationLink(membership, token, Now) is Timestamp).ShouldBeTrue();
        }

        return membership;
    }

    private static Timestamp Later(int minutes) => Timestamp.From(Now.Value.AddMinutes(minutes));

    private static MembershipIdentifier Revoked(
        Pharmacy pharmacy,
        MembershipIdentifier membership)
    {
        (pharmacy.RevokeInvitation(membership) is Unit).ShouldBeTrue();
        return membership;
    }

    private static MembershipIdentifier Accepted(
        Pharmacy pharmacy,
        MembershipIdentifier membership,
        InvitationToken token)
    {
        (pharmacy.AcceptInvitation(token, Anna, DisplayName.From("Anna Berger"), AnnaMail, Now) is Unit).ShouldBeTrue();
        return membership;
    }

    private static InvitationToken Token() => InvitationToken.From(RandomNumberGenerator.GetHexString(64));
}
