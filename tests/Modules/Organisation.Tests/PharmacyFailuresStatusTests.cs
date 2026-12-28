using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

/// <summary>#700: every case of every Organisation operation's refusals, and the status a caller receives for it.</summary>
public class PharmacyFailuresStatusTests
{
    private static readonly PharmacyIdentifier Pharmacy = PharmacyIdentifier.New();
    private static readonly MembershipIdentifier Membership = MembershipIdentifier.New();
    private static readonly Timestamp RefusedAt = Timestamp.From(DateTimeOffset.Parse(
        "2027-04-01T08:00:00Z",
        System.Globalization.CultureInfo.InvariantCulture));

    private static readonly Timestamp RetryAt = Timestamp.From(DateTimeOffset.Parse(
        "2027-04-02T00:00:00Z",
        System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Inviting_someone_already_member_or_invited_is_a_conflict() =>
        PharmacyFailures.From((InviteError)new AlreadyMemberOrInvited(
                Pharmacy,
                EmailAddress.From("anna@example.com")))
            .Status.ShouldBe(HttpStatusCode.Conflict);

    [Fact]
    public void Inviting_beyond_the_pharmacys_daily_cap_is_retried_later() =>
        RetryLater(PharmacyFailures.From((InviteError)new TooManyInvitationsToday(Pharmacy, RetryAt, RefusedAt)));

    [Fact]
    public void Renewing_no_open_invitation_is_not_found() =>
        PharmacyFailures.From((RenewInvitationError)new NoOpenInvitation(Pharmacy, Membership))
            .Status.ShouldBe(HttpStatusCode.NotFound);

    [Fact]
    public void Renewing_within_the_cooldown_is_retried_later() =>
        RetryLater(PharmacyFailures.From(
            (RenewInvitationError)new InvitationRenewedTooSoon(Pharmacy, Membership, RetryAt, RefusedAt)));

    [Fact]
    public void Renewing_beyond_the_pharmacys_daily_cap_is_retried_later() =>
        RetryLater(PharmacyFailures.From(
            (RenewInvitationError)new TooManyInvitationsToday(Pharmacy, RetryAt, RefusedAt)));

    [Fact]
    public void Revoking_no_open_invitation_is_not_found() =>
        PharmacyFailures.From((OpenInvitationError)new NoOpenInvitation(Pharmacy, Membership))
            .Status.ShouldBe(HttpStatusCode.NotFound);

    [Fact]
    public void Changing_no_active_membership_is_not_found() =>
        PharmacyFailures.From((MembershipChangeError)new NoActiveMembership(Pharmacy, Membership))
            .Status.ShouldBe(HttpStatusCode.NotFound);

    [Fact]
    public void Removing_the_last_manager_is_a_conflict() =>
        PharmacyFailures.From((MembershipChangeError)new LastManagerCannotLeave(Pharmacy))
            .Status.ShouldBe(HttpStatusCode.Conflict);

    [Fact]
    public void Mailing_a_recipient_within_its_cooldown_is_retried_later()
    {
        var recipientMailedRecently = new RecipientMailedRecently(
            InvitationRecipientIdentifier.From(Guid.CreateVersion7()),
            RetryAt,
            RefusedAt);

        RetryLater(PharmacyFailures.From((RecipientMailError)recipientMailedRecently));
    }

    [Fact]
    public void Mailing_beyond_the_senders_daily_cap_is_retried_later()
    {
        var tooManyInvitationsSentToday = new TooManyInvitationsSentToday(
            PersonIdentifier.From(Guid.CreateVersion7()),
            RetryAt,
            RefusedAt);

        RetryLater(PharmacyFailures.From((SenderMailError)tooManyInvitationsSentToday));
    }

    [Fact]
    public void Erasing_the_last_manager_is_the_erasures_own_refusal() =>
        ErasureFailures.From((ErasureReleaseError)new LastManagerCannotLeave(Pharmacy))
            .ShouldBe(ErasureFailures.LastManager());

    private static void RetryLater(ApiError error) => error.Status.ShouldBe(HttpStatusCode.TooManyRequests);
}
