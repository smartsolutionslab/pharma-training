using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// The invited person accepts with the token from the link, as Keycloak knows them: the membership starts, the link
/// dies, and every refusal answers with its own code and status.
/// </summary>
public class AcceptInvitationTests
{
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Bert = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly DisplayName AnnaName = DisplayName.From("Anna Berger");
    private static readonly EmailAddress AnnaMail = EmailAddress.From("anna@example.org");

    private readonly InMemoryPharmacyStore store = new();
    private readonly FakeTimeProvider time = new(TestPharmacies.RegisteredAt.Value);
    private readonly Pharmacy pharmacy;
    private readonly MembershipIdentifier invitation;
    private readonly InvitationToken token = Token();

    public AcceptInvitationTests()
    {
        pharmacy = TestPharmacies.Register(Owner);
        invitation = Invite(pharmacy, AnnaMail, token);
        pharmacy.Stored(store);
    }

    [Fact]
    public async Task The_invited_person_accepts_and_is_an_active_member_with_the_name_from_keycloak()
    {
        time.Advance(TimeSpan.FromHours(3));
        var now = time.GetUtcNow();

        var accepted = await AcceptAsync(token, Anna, AnnaMail);

        (accepted is PharmacyIdentifier).ShouldBeTrue();
        accepted.ShouldSucceed().ShouldBe(pharmacy.Id);
        var membership = pharmacy.Membership(invitation);
        membership.Status.ShouldBe(MembershipStatus.Active);
        membership.Active().Person.ShouldBe(Anna);
        membership.Active().Name.ShouldBe(AnnaName);
        membership.Active().StartedAt.ShouldBe(Timestamp.From(now));
        membership.InvitationLinks.ShouldBeEmpty();
        store.Commits.ShouldBe(1);
        var started = store.Published.ShouldHaveSingleItem().ShouldBeOfType<MembershipStartedV1>();
        started.MembershipId.ShouldBe(invitation.Value);
        started.PersonId.ShouldBe(Anna.Value);
        started.PharmacyId.ShouldBe(pharmacy.Id.Value);
        started.DisplayName.ShouldBe("Anna Berger");
        started.JobFunction.ShouldBe(JobFunctionV1.Pta);
        started.Role.ShouldBe(MembershipRoleV1.Employee);
        started.StartedAt.ShouldBe(now);
    }

    [Fact]
    public async Task A_token_no_pharmacy_holds_is_not_found_and_nothing_is_saved_or_announced()
    {
        var accepted = await AcceptAsync(Token(), Anna, AnnaMail);

        (accepted is ApiError).ShouldBeTrue();
        accepted.ShouldBeRefused().ShouldBe(PharmacyFailures.InvitationLinkNotFound());
        ShouldBeNotFound(accepted);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
    }

    [Fact]
    public async Task A_link_no_pharmacy_holds_answers_exactly_what_the_domains_invitation_not_found_maps_to()
    {
        var accepted = await AcceptAsync(Token(), Anna, AnnaMail);

        var mapped = PharmacyFailures.From(PharmacyErrors.InvitationNotFound(pharmacy.Id));
        (accepted is ApiError).ShouldBeTrue();
        accepted.ShouldBeRefused().Code.ShouldBe(mapped.Code);
        accepted.ShouldBeRefused().Message.ShouldBe(mapped.Message);
        accepted.ShouldBeRefused().Status.ShouldBe(mapped.Status);
    }

    [Fact]
    public async Task An_address_keycloak_has_not_verified_is_forbidden_and_nothing_changes_or_is_announced()
    {
        var accepted = await AcceptAsync(token, Anna, AnnaMail, EmailVerification.Unverified);

        (accepted is ApiError).ShouldBeTrue("an unverified address accepted the invitation");
        accepted.ShouldBeRefused().ShouldBe(PharmacyFailures.EmailNotVerified());
        accepted.ShouldBeRefused().Code.ShouldBe("organisation.email-not-verified");
        accepted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        var open = pharmacy.Membership(invitation);
        open.Status.ShouldBe(MembershipStatus.Invited);
        open.Person().ShouldBeNull();
        open.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        pharmacy.DomainEvents.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unverified_address_is_told_so_before_the_link_is_looked_up_so_it_learns_nothing_about_the_link()
    {
        var accepted = await AcceptAsync(Token(), Anna, AnnaMail, EmailVerification.Unverified);

        (accepted is ApiError).ShouldBeTrue();
        accepted.ShouldBeRefused().ShouldBe(PharmacyFailures.EmailNotVerified());
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_invited_person_with_a_verified_address_still_accepts_after_an_unverified_attempt()
    {
        ((await AcceptAsync(token, Anna, AnnaMail, EmailVerification.Unverified)) is ApiError).ShouldBeTrue();

        var accepted = await AcceptAsync(token, Anna, AnnaMail);

        (accepted is PharmacyIdentifier).ShouldBeTrue();
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Active);
        store.Published.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("the same person")]
    [InlineData("another person")]
    public async Task A_used_link_is_not_found(string who)
    {
        ((await AcceptAsync(token, Anna, AnnaMail)) is PharmacyIdentifier).ShouldBeTrue();
        var again = who == "the same person" ? Anna : Bert;

        var second = await AcceptAsync(token, again, AnnaMail);

        ShouldBeNotFound(second);
        store.Commits.ShouldBe(1);
        store.Published.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_revoked_invitations_link_is_not_found()
    {
        (pharmacy.RevokeInvitation(invitation) is Unit).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var accepted = await AcceptAsync(token, Anna, AnnaMail);

        ShouldBeNotFound(accepted);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Revoked);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_renewed_invitations_old_link_is_not_found_and_its_new_link_works()
    {
        var fresh = Token();
        (pharmacy.RenewInvitation(
            invitation,
            Timestamp.From(TestPharmacies.RegisteredAt.Value.AddMinutes(10)),
            InvitationMailLimits.Default) is Unit).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(
            invitation,
            fresh,
            Timestamp.From(TestPharmacies.RegisteredAt.Value.AddMinutes(10))) is Timestamp).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var old = await AcceptAsync(token, Anna, AnnaMail);
        var renewed = await AcceptAsync(fresh, Anna, AnnaMail);

        ShouldBeNotFound(old);
        (renewed is PharmacyIdentifier).ShouldBeTrue();
        renewed.ShouldSucceed().ShouldBe(pharmacy.Id);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Active);
    }

    [Fact]
    public async Task An_invitation_that_ran_out_is_gone_and_stays_open()
    {
        time.Advance(TimeSpan.FromDays(Pharmacy.InvitationValidityDays) + TimeSpan.FromTicks(1));

        var accepted = await AcceptAsync(token, Anna, AnnaMail);

        (accepted is ApiError).ShouldBeTrue();
        accepted.ShouldBeRefused().Code.ShouldBe("organisation.invitation-expired");
        accepted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Gone);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_invitation_is_accepted_at_the_very_instant_it_runs_out()
    {
        time.Advance(TimeSpan.FromDays(Pharmacy.InvitationValidityDays));

        var accepted = await AcceptAsync(token, Anna, AnnaMail);

        (accepted is PharmacyIdentifier).ShouldBeTrue();
    }

    // #294: the expiry is stamped on the database's clock and checked on it, whatever the host's clock says.
    [Fact]
    public async Task An_invitation_is_accepted_on_the_database_clock_while_the_host_clock_is_past_its_expiry()
    {
        var expiresAt = TestPharmacies.RegisteredAt.Value.AddDays(Pharmacy.InvitationValidityDays);
        var host = new FakeTimeProvider(expiresAt.AddDays(1));
        var database = new FakeTimeProvider(expiresAt.AddMinutes(-1));

        var accepted = await BothClocks.Accept(store, host, database)
            .HandleAsync(
                new AcceptInvitation(token, Anna, AnnaName, AccountEmail.From(AnnaMail, EmailVerification.Verified)),
                TestContext.Current.CancellationToken);

        (accepted is PharmacyIdentifier).ShouldBeTrue("the invitation was checked on the host's clock, a day past its expiry, not on the database's, a minute before it");
        var membership = pharmacy.Membership(invitation);
        membership.Status.ShouldBe(MembershipStatus.Active);
        membership.Active().StartedAt.ShouldBe(
            Timestamp.From(expiresAt.AddMinutes(-1)),
            "the membership did not start at the database's instant");
        store.Commits.ShouldBe(1);
        store.Published.ShouldHaveSingleItem().ShouldBeOfType<MembershipStartedV1>().StartedAt.ShouldBe(expiresAt.AddMinutes(-1));
    }

    [Fact]
    public async Task An_invitation_run_out_on_the_database_clock_is_gone_while_the_host_clock_is_before_its_expiry()
    {
        var expiresAt = TestPharmacies.RegisteredAt.Value.AddDays(Pharmacy.InvitationValidityDays);
        var host = new FakeTimeProvider(expiresAt.AddDays(-1));
        var database = new FakeTimeProvider(expiresAt.AddTicks(1));

        var accepted = await BothClocks.Accept(store, host, database)
            .HandleAsync(
                new AcceptInvitation(token, Anna, AnnaName, AccountEmail.From(AnnaMail, EmailVerification.Verified)),
                TestContext.Current.CancellationToken);

        (accepted is ApiError).ShouldBeTrue("the invitation was checked on the host's clock, a day before its expiry, not on the database's, a tick past it");
        accepted.ShouldBeRefused().Code.ShouldBe("organisation.invitation-expired");
        accepted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Gone);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_forwarded_link_is_forbidden_and_the_invited_person_can_still_accept_it()
    {
        var forwarded = await AcceptAsync(token, Bert, EmailAddress.From("bert@example.org"));

        (forwarded is ApiError).ShouldBeTrue();
        forwarded.ShouldBeRefused().Code.ShouldBe("organisation.invitation-for-another-address");
        forwarded.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        var open = pharmacy.Membership(invitation);
        open.Status.ShouldBe(MembershipStatus.Invited);
        open.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();

        ((await AcceptAsync(token, Anna, AnnaMail)) is PharmacyIdentifier).ShouldBeTrue();
    }

    [Fact]
    public async Task An_address_in_upper_case_from_keycloak_is_the_invited_address()
    {
        var accepted = await AcceptAsync(token, Anna, EmailAddress.From("Anna@Example.org"));

        (accepted is PharmacyIdentifier).ShouldBeTrue();
        pharmacy.Membership(invitation).Active().Person.ShouldBe(Anna);
    }

    [Fact]
    public async Task A_person_already_active_in_the_pharmacy_is_a_conflict_and_the_invitation_stays_open()
    {
        var accepted = await AcceptAsync(token, Owner, AnnaMail);

        (accepted is ApiError).ShouldBeTrue();
        accepted.ShouldBeRefused().Code.ShouldBe("organisation.person-already-member");
        accepted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        var open = pharmacy.Membership(invitation);
        open.Status.ShouldBe(MembershipStatus.Invited);
        open.InvitationLinks.Select(link => link.Hash).ShouldBe([InvitationTokenHash.Of(token)]);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_person_accepts_invitations_of_two_pharmacies_and_is_active_in_both()
    {
        var second = TestPharmacies.Register(PersonIdentifier.From(Guid.CreateVersion7()), "Markt-Apotheke");
        var secondToken = Token();
        var secondInvitation = Invite(second, AnnaMail, secondToken);
        second.Stored(store);

        var first = await AcceptAsync(token, Anna, AnnaMail);
        var other = await AcceptAsync(secondToken, Anna, AnnaMail);

        (first is PharmacyIdentifier).ShouldBeTrue();
        (other is PharmacyIdentifier).ShouldBeTrue();
        first.ShouldSucceed().ShouldBe(pharmacy.Id);
        other.ShouldSucceed().ShouldBe(second.Id);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Active);
        second.Membership(secondInvitation).Status.ShouldBe(MembershipStatus.Active);
        pharmacy.Membership(invitation).Active().Person.ShouldBe(Anna);
        second.Membership(secondInvitation).Active().Person.ShouldBe(Anna);
        var started = store.Published.OfType<MembershipStartedV1>().ToList();
        started.Count.ShouldBe(2);
        started.Select(e => e.PharmacyId).ShouldBe([pharmacy.Id.Value, second.Id.Value], ignoreOrder: true);
        started.ShouldAllBe(e => e.PersonId == Anna.Value);
    }

    private static void ShouldBeNotFound(Result<PharmacyIdentifier> result)
    {
        (result is ApiError).ShouldBeTrue("the dead link was accepted");
        result.ShouldBeRefused().Code.ShouldBe("organisation.invitation-not-found");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        result.ShouldBeRefused().Message.ShouldBe(PharmacyFailures.InvitationLinkNotFound().Message);
    }

    // #513, owner decision 2: an accept is the other way a membership of the person starts after the erasure request,
    // so a person whose erasure is pending cannot accept, whichever address the invitation names.
    [Fact]
    public async Task A_person_whose_erasure_is_pending_cannot_accept_and_nothing_is_saved()
    {
        PendingErasureOf(Anna);

        var refused = await AcceptAsync(token, Anna, AnnaMail);

        (refused is ApiError).ShouldBeTrue("a person whose erasure is pending accepted");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-pending");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
        pharmacy.Membership(invitation).InvitationLinks.ShouldHaveSingleItem();
        store.Published.OfType<MembershipStartedV1>().ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the refusal ends the transaction that holds the person at once");
    }

    [Fact]
    public async Task The_person_is_held_before_their_pending_erasure_is_looked_up()
    {
        ((await AcceptAsync(token, Anna, AnnaMail)) is PharmacyIdentifier).ShouldBeTrue();

        store.ErasureSteps.ShouldBe(["hold person", "find pending"]);
    }

    // #513's review: a hold of the person waited for past the lock timeout answers the retryable lost race, not a 500.
    [Fact]
    public async Task An_accept_whose_hold_times_out_answers_concurrent_save_and_saves_nothing()
    {
        store.HoldsTimeOut = true;

        var refused = await AcceptAsync(token, Anna, AnnaMail);

        (refused is ApiError).ShouldBeTrue("an accept whose hold timed out was accepted");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        pharmacy.Membership(invitation).Status.ShouldBe(MembershipStatus.Invited);
        store.ErasureSteps.ShouldBe(["hold person"]);
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the timed-out hold ends its transaction at once");
    }

    // #513's review: a refusal after the person is held ends the transaction that holds them at once.
    [Fact]
    public async Task An_unknown_link_after_the_person_is_held_rolls_back_at_once()
    {
        var refused = await AcceptAsync(Token(), Anna, AnnaMail);

        refused.ShouldBeRefused().ShouldBe(PharmacyFailures.InvitationLinkNotFound());
        store.Rollbacks.ShouldBe(1, "the refusal left the person's hold to the end of the scope");
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_refusal_by_the_pharmacy_after_the_person_is_held_rolls_back_at_once()
    {
        var refused = await AcceptAsync(token, Anna, EmailAddress.From("someone-else@example.org"));

        refused.ShouldBeRefused().Code.ShouldBe("organisation.invitation-for-another-address");
        store.Rollbacks.ShouldBe(1, "the refusal left the person's hold to the end of the scope");
        store.Commits.ShouldBe(0);
    }

    // #538's review: TryCommitAsync only answers the lost race; the handler ends the transaction that holds the person.
    [Fact]
    public async Task A_lost_race_after_the_person_is_held_rolls_back_at_once()
    {
        store.LoseNextCommit();

        var lost = await AcceptAsync(token, Anna, AnnaMail);

        lost.ShouldBeRefused().Code.ShouldBe("organisation.invitation-changed");
        store.Rollbacks.ShouldBe(1, "the lost race left the person's hold to the end of the scope");
    }

    /// <summary>A pending erasure of the person in the log: its confirmation is not handled yet, so it holds the person.</summary>
    private void PendingErasureOf(PersonIdentifier person) =>
        store.StoredErasures.Add(Erasure.Request(ErasureIdentifier.New(), person, Owner, TestPharmacies.RegisteredAt));

    private static MembershipIdentifier Invite(
        Pharmacy pharmacy,
        EmailAddress email,
        InvitationToken token)
    {
        var membership = pharmacy.Invite(
            MembershipIdentifier.New(),
            email,
            JobFunction.Pta,
            MembershipRole.Employee,
            TestPharmacies.RegisteredAt,
            InvitationMailLimits.Default).ShouldSucceed();
        (pharmacy.IssueInvitationLink(membership, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        return membership;
    }

    private static InvitationToken Token() => InvitationToken.From(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)));

    private Task<Result<PharmacyIdentifier>> AcceptAsync(
        InvitationToken presented,
        PersonIdentifier person,
        EmailAddress email,
        EmailVerification verification = EmailVerification.Verified) =>
        BothClocks.Accept(store, time)
            .HandleAsync(
                new AcceptInvitation(presented, person, AnnaName, AccountEmail.From(email, verification)),
                TestContext.Current.CancellationToken);
}
