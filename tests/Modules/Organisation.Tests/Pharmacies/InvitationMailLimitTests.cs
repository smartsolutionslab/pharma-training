using System.Security.Cryptography;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// Each invite and each renewal requests one invitation mail, and the pharmacy limits them: an invitation is renewed
/// at most once per cooldown (10 minutes by default), counted from its latest mail request, and a pharmacy requests
/// at most so many mails per UTC calendar day (50 by default). A refusal changes nothing, raises nothing and counts
/// toward neither limit; issuing, withdrawing and recording links count toward neither.
/// </summary>
public class InvitationMailLimitTests
{
    private const string RenewedTooSoon = "organisation.invitation-renewed-too-soon";
    private const string TooManyToday = "organisation.too-many-invitations-today";

    private static readonly DateTimeOffset Start = new(2027, 4, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NextMidnight = new(2027, 4, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly InvitationMailLimits CapOfThree = new(
        RenewCooldown.From(TimeSpan.FromMinutes(10)),
        DailyMailCap.From(3));

    [Fact]
    public void A_renewal_within_the_cooldown_is_refused_with_the_instant_it_may_be_renewed()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);

        var refused = pharmacy.RenewInvitation(
            invitation,
            At(Start.AddMinutes(10).AddSeconds(-1)),
            InvitationMailLimits.Default);

        (refused is RenewInvitationError).ShouldBeTrue("an invitation was renewed 9:59 minutes after its invite");
        refused.ShouldBeRefused().Value.ShouldBeOfType<InvitationRenewedTooSoon>().Code.ShouldBe(RenewedTooSoon);
        var tooSoon = refused.ShouldBeRefused().Value.ShouldBeOfType<InvitationRenewedTooSoon>();
        tooSoon.Pharmacy.ShouldBe(pharmacy.Id);
        tooSoon.Membership.ShouldBe(invitation);
        tooSoon.RetryAt.ShouldBe(At(Start.AddMinutes(10)));
    }

    [Fact]
    public void A_renewal_once_the_cooldown_has_passed_is_accepted()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);

        var renewed = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(10)), InvitationMailLimits.Default);

        (renewed is Unit).ShouldBeTrue("an invitation was refused a renewal 10 minutes after its invite");
        pharmacy.Membership(invitation).Invited().RequestedAt.ShouldBe(At(Start.AddMinutes(10)));
        pharmacy.Membership(invitation).InvitationVersion.ShouldBe(InvitationVersion.From(2));
    }

    [Fact]
    public void The_cooldown_runs_from_the_latest_renewal_not_the_invite()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);
        (pharmacy.RenewInvitation(
            invitation,
            At(Start.AddMinutes(10)),
            InvitationMailLimits.Default) is Unit).ShouldBeTrue();

        var refused = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(15)), InvitationMailLimits.Default);
        var renewed = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(20)), InvitationMailLimits.Default);

        (refused is RenewInvitationError).ShouldBeTrue("an invitation was renewed 5 minutes after its last renewal");
        refused.ShouldBeRefused().Value.ShouldBeOfType<InvitationRenewedTooSoon>().RetryAt.ShouldBe(At(Start.AddMinutes(20)));
        (renewed is Unit).ShouldBeTrue("an invitation was refused a renewal 10 minutes after its last renewal");
    }

    // #294: a request time a cooldown or more ahead of now is not trusted, as the recipient rule does not trust one.
    [Fact]
    public void A_renewal_whose_request_time_is_a_cooldown_ahead_is_accepted()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start.AddMinutes(10));

        var renewed = pharmacy.RenewInvitation(invitation, At(Start), InvitationMailLimits.Default);

        (renewed is Unit).ShouldBeTrue("an invitation whose request time lies exactly a cooldown ahead was refused a renewal");
        pharmacy.Membership(invitation).Invited().RequestedAt.ShouldBe(At(Start));
        pharmacy.Membership(invitation).InvitationVersion.ShouldBe(InvitationVersion.From(2));
    }

    [Fact]
    public void A_renewal_whose_request_time_is_far_ahead_is_accepted()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start.AddDays(365));

        var renewed = pharmacy.RenewInvitation(invitation, At(Start), InvitationMailLimits.Default);

        (renewed is Unit).ShouldBeTrue("an invitation whose request time lies a year ahead was refused a renewal");
        pharmacy.Membership(invitation).Invited().RequestedAt.ShouldBe(At(Start));
    }

    [Fact]
    public void A_request_time_less_than_a_cooldown_ahead_is_trusted()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var requestedAt = Start.AddMinutes(10).AddSeconds(-1);
        var invitation = Invite(pharmacy, "anna@example.org", requestedAt);

        var refused = pharmacy.RenewInvitation(invitation, At(Start), InvitationMailLimits.Default);

        (refused is RenewInvitationError).ShouldBeTrue("an invitation whose request time lies less than a cooldown ahead was renewed");
        refused.ShouldBeRefused().Value.ShouldBeOfType<InvitationRenewedTooSoon>().RetryAt.ShouldBe(At(requestedAt.AddMinutes(10)));
    }

    // #294: a refusal carries the instant it was refused at, the now its retry instant was computed from.
    [Fact]
    public void A_renewal_refused_within_the_cooldown_carries_the_instant_it_was_refused_at()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);

        var refused = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(4)), InvitationMailLimits.Default);

        refused.ShouldBeRefused().Value.ShouldBeOfType<InvitationRenewedTooSoon>().RefusedAt.ShouldBe(At(Start.AddMinutes(4)));
    }

    [Fact]
    public void An_invite_refused_at_the_daily_cap_carries_the_instant_it_was_refused_at()
    {
        var capOfOne = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(1));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", Start, capOfOne);

        var refused = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddHours(14)),
            capOfOne);

        refused.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().RefusedAt.ShouldBe(At(Start.AddHours(14)));
    }

    [Fact]
    public void A_refused_renewal_changes_nothing_and_raises_nothing()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);
        (pharmacy.IssueInvitationLink(invitation, Token(), At(Start)) is Timestamp).ShouldBeTrue();
        pharmacy.ClearDomainEvents();
        var membership = pharmacy.Membership(invitation);
        var version = membership.InvitationVersion;
        var links = membership.InvitationLinks.ToList();
        var expiresAt = membership.Invited().ExpiresAt;
        var requestedAt = membership.Invited().RequestedAt;
        var day = pharmacy.InvitationMailDay;
        var count = pharmacy.InvitationMailsThatDay;

        var refused = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(5)), InvitationMailLimits.Default);

        (refused is RenewInvitationError).ShouldBeTrue();
        membership.InvitationVersion.ShouldBe(version);
        membership.InvitationLinks.ShouldBe(links);
        membership.Invited().ExpiresAt.ShouldBe(expiresAt);
        membership.Invited().RequestedAt.ShouldBe(requestedAt);
        pharmacy.InvitationMailDay.ShouldBe(day);
        pharmacy.InvitationMailsThatDay.ShouldBe(count);
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void A_pharmacy_at_its_daily_cap_is_refused_until_the_next_utc_day()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", Start, CapOfThree);
        Invite(pharmacy, "ben@example.org", Start.AddHours(1), CapOfThree);
        Invite(pharmacy, "cleo@example.org", Start.AddHours(2), CapOfThree);
        pharmacy.ClearDomainEvents();
        var memberships = pharmacy.Memberships.Count;

        var refused = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("dora@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddHours(3)),
            CapOfThree);

        (refused is InviteError).ShouldBeTrue("a fourth invitation mail was requested on a day capped at three");
        refused.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().Code.ShouldBe(TooManyToday);
        var tooMany = refused.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>();
        tooMany.Pharmacy.ShouldBe(pharmacy.Id);
        tooMany.RetryAt.ShouldBe(At(NextMidnight));
        pharmacy.Memberships.Count.ShouldBe(memberships);
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(3);
        pharmacy.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void The_daily_cap_counts_invites_and_renewals_together()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var anna = Invite(pharmacy, "anna@example.org", Start, CapOfThree);
        var ben = Invite(pharmacy, "ben@example.org", Start, CapOfThree);
        (pharmacy.RenewInvitation(anna, At(Start.AddMinutes(10)), CapOfThree) is Unit).ShouldBeTrue();

        var invite = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddMinutes(11)),
            CapOfThree);
        var renewal = pharmacy.RenewInvitation(ben, At(Start.AddMinutes(20)), CapOfThree);

        (invite is InviteError).ShouldBeTrue("a fourth mail was requested after two invites and a renewal on a day capped at three");
        invite.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().Code.ShouldBe(TooManyToday);
        (renewal is RenewInvitationError).ShouldBeTrue("a renewal past its cooldown was mailed beyond the day's cap");
        renewal.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().Code.ShouldBe(TooManyToday);
        renewal.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().RetryAt.ShouldBe(At(NextMidnight));
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(3);
    }

    [Fact]
    public void A_new_utc_day_starts_the_count_afresh()
    {
        var limits = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(2));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", NextMidnight.AddMinutes(-2), limits);
        Invite(pharmacy, "ben@example.org", NextMidnight.AddMinutes(-1), limits);

        var lastMinute = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(NextMidnight.AddSeconds(-1)),
            limits);
        var midnight = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(NextMidnight),
            limits);

        (lastMinute is InviteError).ShouldBeTrue("a third mail was requested at 23:59:59 UTC on a day capped at two");
        lastMinute.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().RetryAt.ShouldBe(At(NextMidnight));
        (midnight is MembershipIdentifier).ShouldBeTrue("the next UTC day still counted the day before's mails");
        pharmacy.InvitationMailDay.ShouldBe(UtcDay.Of(At(NextMidnight)));
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(1);
    }

    [Fact]
    public void A_stored_day_of_tomorrow_is_the_counted_day_so_a_clock_behind_does_not_restart_the_count()
    {
        var limits = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(2));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", NextMidnight.AddSeconds(30), limits);

        var behind = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(NextMidnight.AddSeconds(-10)),
            limits);
        var counted = pharmacy.InvitationMailsThatDay.Value;
        var day = pharmacy.InvitationMailDay;
        var third = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(NextMidnight.AddSeconds(-5)),
            limits);

        (behind is MembershipIdentifier).ShouldBeTrue("the second mail of a day capped at two was refused");
        counted.ShouldBe(2, "a clock 40 seconds behind restarted the next day's count");
        day.ShouldBe(UtcDay.Of(At(NextMidnight)), "a clock behind moved the counted day back");
        (third is InviteError).ShouldBeTrue("a third mail was requested on a day capped at two from a clock behind");
        third.ShouldBeRefused().Value.ShouldBeOfType<TooManyInvitationsToday>().RetryAt.ShouldBe(At(NextMidnight.AddDays(1)));
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(2);
    }

    [Fact]
    public void A_stored_day_more_than_one_day_ahead_is_discarded_and_today_starts_the_tally_afresh()
    {
        var limits = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(2));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", Start.AddDays(3), limits);
        Invite(pharmacy, "ben@example.org", Start.AddDays(3).AddMinutes(1), limits);

        var today = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start),
            limits);

        (today is MembershipIdentifier).ShouldBeTrue("a stored day three days ahead with its tally at the cap refused today's first mail");
        pharmacy.InvitationMailDay.ShouldBe(
            UtcDay.Of(At(Start)),
            "a stored day three days ahead was kept as the counted day");
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(1, "a stored day three days ahead kept its tally");
    }

    [Fact]
    public void A_stored_day_at_the_end_of_the_calendar_never_locks_invitation_mail()
    {
        var limits = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(1));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", Start, limits);
        typeof(Pharmacy).GetProperty(nameof(Pharmacy.InvitationMailDay)).ShouldNotBeNull().SetValue(
            pharmacy,
            UtcDay.From(DateOnly.MaxValue));

        var twoDaysLater = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddDays(2)),
            limits);
        var monthLater = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddDays(30)),
            limits);

        (twoDaysLater is MembershipIdentifier).ShouldBeTrue("a stored day of 9999-12-31 still refused invitation mail two days later");
        (monthLater is MembershipIdentifier).ShouldBeTrue("a stored day of 9999-12-31 still refused invitation mail 30 days later");
        pharmacy.InvitationMailDay.ShouldBe(UtcDay.Of(At(Start.AddDays(30))));
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(1);
    }

    [Fact]
    public void A_stored_day_beyond_tomorrow_is_reported_so_the_clock_fault_can_be_logged()
    {
        var registered = TestPharmacies.Register(Owner);
        var ahead = TestPharmacies.Register(Owner);
        Invite(ahead, "anna@example.org", Start.AddDays(3));

        var beyond = ahead.InvitationMailDayBeyondTomorrow(At(Start));
        var tomorrow = ahead.InvitationMailDayBeyondTomorrow(At(Start.AddDays(2)));
        var today = ahead.InvitationMailDayBeyondTomorrow(At(Start.AddDays(3)));
        var none = registered.InvitationMailDayBeyondTomorrow(At(Start));

        beyond.ShouldNotBeNull("a stored day three days ahead was not reported");
        beyond.ShouldBe(UtcDay.Of(At(Start.AddDays(3))));
        tomorrow.ShouldBeNull("a stored day of tomorrow was reported");
        today.ShouldBeNull("a stored day of today was reported");
        none.ShouldBeNull("a pharmacy that has counted nothing was reported");
    }

    [Fact]
    public void An_invite_refused_as_already_invited_counts_toward_nothing()
    {
        var limits = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(2));
        var pharmacy = TestPharmacies.Register(Owner);
        Invite(pharmacy, "anna@example.org", Start, limits);

        var again = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("anna@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddMinutes(1)),
            limits);
        var counted = pharmacy.InvitationMailsThatDay.Value;
        var ben = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(Start.AddMinutes(2)),
            limits);

        (again is InviteError).ShouldBeTrue();
        again.ShouldBeRefused().Value.ShouldBeOfType<AlreadyMemberOrInvited>().Code.ShouldBe("organisation.already-member-or-invited");
        counted.ShouldBe(1, "the refused invite was counted");
        (ben is MembershipIdentifier).ShouldBeTrue("the second mail of a day capped at two was refused after a refused invite");
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(2);
    }

    [Fact]
    public void Issuing_withdrawing_and_recording_links_counts_toward_neither_limit()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);
        var withdrawn = Token();
        (pharmacy.IssueInvitationLink(invitation, withdrawn, At(Start.AddMinutes(1))) is Timestamp).ShouldBeTrue();
        (pharmacy.WithdrawInvitationLink(invitation, withdrawn) is Unit).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(invitation, Token(), At(Start.AddMinutes(2))) is Timestamp).ShouldBeTrue();
        (pharmacy.RecordInvitationMailed(
            invitation,
            pharmacy.Membership(invitation).InvitationVersion) is Unit).ShouldBeTrue();

        pharmacy.Membership(invitation).Invited().RequestedAt.ShouldBe(At(Start));
        pharmacy.InvitationMailDay.ShouldBe(UtcDay.Of(At(Start)));
        pharmacy.InvitationMailsThatDay.Value.ShouldBe(1);
        (pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(10)), InvitationMailLimits.Default) is Unit)
            .ShouldBeTrue("the cooldown ran from a link issued after the invite, not from the invite");
    }

    [Fact]
    public void A_revoked_invitation_renewed_within_the_cooldown_is_still_no_open_invitation()
    {
        var pharmacy = TestPharmacies.Register(Owner);
        var invitation = Invite(pharmacy, "anna@example.org", Start);
        (pharmacy.RevokeInvitation(invitation) is Unit).ShouldBeTrue();

        var refused = pharmacy.RenewInvitation(invitation, At(Start.AddMinutes(1)), InvitationMailLimits.Default);

        (refused is RenewInvitationError).ShouldBeTrue();
        refused.ShouldBeRefused().Value.ShouldBeOfType<NoOpenInvitation>().Code.ShouldBe("organisation.no-open-invitation");
    }

    [Fact]
    public void A_founder_is_never_mailed_so_a_registered_pharmacy_has_counted_nothing()
    {
        var pharmacy = TestPharmacies.Register(Owner);

        pharmacy.InvitationMailDay.ShouldBeNull();
        pharmacy.InvitationMailsThatDay.ShouldBe(InvitationMailCount.Zero);
        (pharmacy.Memberships.ShouldHaveSingleItem().State is ActiveMembership).ShouldBeTrue();
    }

    [Fact]
    public void By_default_an_invitation_is_renewed_at_most_every_10_minutes_and_a_pharmacy_mails_at_most_50_a_day()
    {
        InvitationMailLimits.Default.RenewCooldown.Value.ShouldBe(TimeSpan.FromMinutes(10));
        InvitationMailLimits.Default.DailyMailCap.Value.ShouldBe(50);
    }

    private static Timestamp At(DateTimeOffset instant) => Timestamp.From(instant);

    private static MembershipIdentifier Invite(
        Pharmacy pharmacy,
        string email,
        DateTimeOffset at,
        InvitationMailLimits? limits = null)
    {
        var invited = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From(email),
            JobFunction.Pta,
            MembershipRole.Employee,
            At(at),
            limits ?? InvitationMailLimits.Default);
        (invited is MembershipIdentifier).ShouldBeTrue($"inviting {email} at {at:O} was refused");
        return invited.ShouldSucceed();
    }

    private static InvitationToken Token() => InvitationToken.From(RandomNumberGenerator.GetHexString(64));
}
