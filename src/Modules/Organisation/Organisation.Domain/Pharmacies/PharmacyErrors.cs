namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>
/// Everything the Pharmacy aggregate refuses, each with its own code; the Application maps them to an ApiError. A
/// factory whose error is a case of one operation's union returns that union; one whose error is a case of several
/// returns the error itself, which converts to each of them.
/// </summary>
public static class PharmacyErrors
{
    public static InviteError AlreadyMemberOrInvited(
        PharmacyIdentifier pharmacy,
        EmailAddress email) => new AlreadyMemberOrInvited(pharmacy, email);

    public static NoOpenInvitation NoOpenInvitation(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new NoOpenInvitation(pharmacy, membership);

    /// <summary>Issuing a link for an invitation that has run out; accepting one is <see cref="AcceptedAfterExpiry"/>.</summary>
    public static InvitationExpired InvitationExpired(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new InvitationExpired(pharmacy, membership);

    /// <summary>Issuing a link for an invitation version that holds <see cref="Pharmacy.MaxInvitationLinksPerVersion"/> already.</summary>
    public static IssueInvitationLinkError InvitationLinkLimitReached(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new InvitationLinkLimitReached(pharmacy, membership);

    /// <summary>Renewing an invitation within its cooldown, before <paramref name="retryAt"/>, refused at <paramref name="refusedAt"/>.</summary>
    public static RenewInvitationError InvitationRenewedTooSoon(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership,
        Timestamp retryAt,
        Timestamp refusedAt) => new InvitationRenewedTooSoon(pharmacy, membership, retryAt, refusedAt);

    /// <summary>Requesting an invitation mail beyond the pharmacy's daily cap, before <paramref name="retryAt"/>, refused at <paramref name="refusedAt"/>.</summary>
    public static TooManyInvitationsToday TooManyInvitationsToday(
        PharmacyIdentifier pharmacy,
        Timestamp retryAt,
        Timestamp refusedAt) => new TooManyInvitationsToday(pharmacy, retryAt, refusedAt);

    public static AcceptInvitationError InvitationNotFound(PharmacyIdentifier pharmacy) => new InvitationNotFound(pharmacy);

    /// <summary>Accepting an invitation that has run out: the same <see cref="Pharmacies.InvitationExpired"/>, as one of accept's refusals.</summary>
    public static AcceptInvitationError AcceptedAfterExpiry(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new InvitationExpired(pharmacy, membership);

    public static AcceptInvitationError InvitationForAnotherAddress(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new InvitationForAnotherAddress(pharmacy, membership);

    public static AcceptInvitationError PersonAlreadyMember(
        PharmacyIdentifier pharmacy,
        PersonIdentifier person) => new PersonAlreadyMember(pharmacy, person);

    public static MembershipChangeError NoActiveMembership(
        PharmacyIdentifier pharmacy,
        MembershipIdentifier membership) => new NoActiveMembership(pharmacy, membership);

    public static LastManagerCannotLeave LastManagerCannotLeave(PharmacyIdentifier pharmacy) => new(pharmacy);
}
