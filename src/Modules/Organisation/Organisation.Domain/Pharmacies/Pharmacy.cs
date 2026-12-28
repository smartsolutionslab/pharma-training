using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>
/// A pharmacy with its memberships. They live inside the aggregate because two rules need all of them at once:
/// there is always at least one active manager, and a person or address is active or invited at most once.
/// </summary>
public sealed class Pharmacy : AggregateRoot<PharmacyIdentifier>
{
    /// <summary>How long an invitation link works.</summary>
    public const int InvitationValidityDays = 14;

    /// <summary>
    /// How many links one invitation version may hold, so a mail that keeps being retried cannot mint links without
    /// limit. The invitee holds the earlier ones; a renewal clears them.
    /// </summary>
    public const int MaxInvitationLinksPerVersion = 5;

    private readonly List<Membership> memberships = [];

    private Pharmacy(
        PharmacyIdentifier id,
        PharmacyName name,
        Timestamp registeredAt)
        : base(id)
    {
        Name = name;
        RegisteredAt = registeredAt;
    }

    public PharmacyName Name { get; private set; }

    public Timestamp RegisteredAt { get; }

    public IReadOnlyList<Membership> Memberships => memberships;

    /// <summary>The UTC day of the pharmacy's latest counted invitation mail; none before its first.</summary>
    public UtcDay? InvitationMailDay { get; private set; }

    /// <summary>How many invitation mails the pharmacy requested on <see cref="InvitationMailDay"/>.</summary>
    public InvitationMailCount InvitationMailsThatDay { get; private set; } = InvitationMailCount.Zero;

    /// <summary>The person who registers the pharmacy becomes its first manager at once.</summary>
    public static Pharmacy Register(
        PharmacyIdentifier id,
        PharmacyName name,
        MembershipIdentifier founderMembership,
        PersonIdentifier founder,
        DisplayName founderName,
        EmailAddress founderEmail,
        JobFunction founderJobFunction,
        Timestamp now)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(name).IsNotNull();
        Ensure.That(founderMembership).IsNotNull();
        Ensure.That(founder).IsNotNull();
        Ensure.That(founderName).IsNotNull();
        Ensure.That(founderEmail).IsNotNull();
        Ensure.That(now).IsNotNull();

        var pharmacy = new Pharmacy(id, name, now);
        var membership = Membership.Founder(
            founderMembership,
            founderEmail,
            founder,
            founderName,
            founderJobFunction,
            now);
        pharmacy.memberships.Add(membership);
        pharmacy.Raise(new PharmacyRegistered(id, name));
        var membershipStarted = new MembershipStarted(
            id,
            membership.Id,
            founder,
            founderName,
            founderJobFunction,
            MembershipRole.Manager,
            now);
        pharmacy.Raise(membershipStarted);
        return pharmacy;
    }

    /// <summary>
    /// Invites the address, valid for 14 days from now. The invitation holds no link yet: its mail issues one
    /// (<see cref="IssueInvitationLink"/>), so no token exists before the mail is sent. Its mail counts toward the
    /// pharmacy's daily cap, which refuses it once reached.
    /// </summary>
    public Result<MembershipIdentifier, InviteError> Invite(
        MembershipIdentifier id,
        EmailAddress email,
        JobFunction jobFunction,
        MembershipRole role,
        Timestamp now,
        InvitationMailLimits limits)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(email).IsNotNull();
        Ensure.That(now).IsNotNull();
        Ensure.That(limits).IsNotNull();

        if (memberships.Any(m => m.Holds(email) && m.Status is MembershipStatus.Invited or MembershipStatus.Active))
        {
            return PharmacyErrors.AlreadyMemberOrInvited(Id, email);
        }

        if (DailyCapReached(now, limits.DailyMailCap) is { } tomorrow)
        {
            return (InviteError)PharmacyErrors.TooManyInvitationsToday(Id, tomorrow, now);
        }

        var expiresAt = now.PlusDays(InvitationValidityDays);
        CountInvitationMail(now);
        memberships.Add(Membership.Invited(id, email, jobFunction, role, now, expiresAt));
        Raise(new MemberInvited(Id, id, expiresAt));
        return id;
    }

    /// <summary>
    /// Renews an invitation that is still open or has run out: its next version, valid for 14 days from now, and every
    /// earlier link stops working at once. Its new mail issues the new link. It is refused within the cooldown since
    /// the invitation's latest mail request, and once the pharmacy's daily cap is reached.
    /// </summary>
    public Result<Unit, RenewInvitationError> RenewInvitation(
        MembershipIdentifier membership,
        Timestamp now,
        InvitationMailLimits limits)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();
        Ensure.That(limits).IsNotNull();

        if (Find(membership) is not { State: InvitedMembership invited } found)
        {
            return (RenewInvitationError)PharmacyErrors.NoOpenInvitation(Id, membership);
        }

        if (invited.RenewableFrom(now, limits.RenewCooldown) is { } renewableFrom && now < renewableFrom)
        {
            return PharmacyErrors.InvitationRenewedTooSoon(Id, membership, renewableFrom, now);
        }

        if (DailyCapReached(now, limits.DailyMailCap) is { } tomorrow)
        {
            return (RenewInvitationError)PharmacyErrors.TooManyInvitationsToday(Id, tomorrow, now);
        }

        var expiresAt = now.PlusDays(InvitationValidityDays);
        CountInvitationMail(now);
        found.RenewInvitation(invited, now, expiresAt);
        Raise(new MemberInvited(Id, membership, expiresAt));
        return Unit.Value;
    }

    /// <summary>
    /// Issues a link of an open invitation that has not run out: the token's hash joins those issued for the current
    /// version, which keep working, up to <see cref="MaxInvitationLinksPerVersion"/>. Answers its expiry.
    /// </summary>
    public Result<Timestamp, IssueInvitationLinkError> IssueInvitationLink(
        MembershipIdentifier membership,
        InvitationToken token,
        Timestamp now)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(token).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Find(membership) is not { State: InvitedMembership invited } found)
        {
            return (IssueInvitationLinkError)PharmacyErrors.NoOpenInvitation(Id, membership);
        }

        // A link that would be dead on arrival is never issued; the manager renews a lapsed invitation.
        if (invited.ExpiresAt < now) return (IssueInvitationLinkError)PharmacyErrors.InvitationExpired(Id, membership);

        if (found.HoldsMostLinks()) return PharmacyErrors.InvitationLinkLimitReached(Id, membership);

        found.IssueLink(InvitationTokenHash.Of(token));
        Raise(new InvitationLinkIssued(Id, membership));
        return invited.ExpiresAt;
    }

    /// <summary>
    /// Takes back a link whose mail never reached the mail server, so it neither opens the invitation nor counts towards
    /// <see cref="MaxInvitationLinksPerVersion"/>. A link the invitation no longer holds (it was renewed, accepted or
    /// revoked since) is already gone: nothing changes then.
    /// </summary>
    public Result<Unit, OpenInvitationError> WithdrawInvitationLink(
        MembershipIdentifier membership,
        InvitationToken token)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(token).IsNotNull();

        if (Find(membership) is not { State: InvitedMembership } invited)
        {
            return (OpenInvitationError)PharmacyErrors.NoOpenInvitation(Id, membership);
        }

        if (invited.WithdrawLink(InvitationTokenHash.Of(token)))
        {
            Raise(new InvitationLinkWithdrawn(Id, membership));
        }

        return Unit.Value;
    }

    /// <summary>
    /// Records that the mail of the open invitation's version was sent, so a redelivery of its request does not mail it
    /// again. A version that is no longer the open one (renewed, accepted or revoked since) is refused.
    /// </summary>
    public Result<Unit, OpenInvitationError> RecordInvitationMailed(
        MembershipIdentifier membership,
        InvitationVersion version)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(version).IsNotNull();

        if (Find(membership) is not { State: InvitedMembership invited } found || found.InvitationVersion != version)
        {
            return (OpenInvitationError)PharmacyErrors.NoOpenInvitation(Id, membership);
        }

        found.RecordMailed(invited, version);
        Raise(new InvitationMailed(Id, membership, version));
        return Unit.Value;
    }

    /// <param name="token">The secret from the invitation link.</param>
    /// <param name="person">The person accepting, as Keycloak knows them.</param>
    /// <param name="name">The name the person goes by in Keycloak.</param>
    /// <param name="email">The address Keycloak verified for the person; it must be the invited one.</param>
    /// <param name="now">The moment of accepting.</param>
    public Result<Unit, AcceptInvitationError> AcceptInvitation(
        InvitationToken token,
        PersonIdentifier person,
        DisplayName name,
        EmailAddress email,
        Timestamp now)
    {
        Ensure.That(token).IsNotNull();
        Ensure.That(person).IsNotNull();
        Ensure.That(name).IsNotNull();
        Ensure.That(email).IsNotNull();
        Ensure.That(now).IsNotNull();

        var hash = InvitationTokenHash.Of(token);
        if (memberships.SingleOrDefault(m => m.Holds(hash)) is not { State: InvitedMembership invited } found)
        {
            return PharmacyErrors.InvitationNotFound(Id);
        }

        if (invited.ExpiresAt < now) return PharmacyErrors.AcceptedAfterExpiry(Id, found.Id);

        if (invited.Email != email) return PharmacyErrors.InvitationForAnotherAddress(Id, found.Id);

        if (memberships.Any(m => m.IsOf(person) && m.Status == MembershipStatus.Active))
        {
            return PharmacyErrors.PersonAlreadyMember(Id, person);
        }

        found.Activate(invited, person, name, now);
        Raise(new MembershipStarted(Id, found.Id, person, name, found.JobFunction, found.Role, now));
        return Unit.Value;
    }

    public Result<Unit, OpenInvitationError> RevokeInvitation(MembershipIdentifier membership)
    {
        Ensure.That(membership).IsNotNull();

        if (Find(membership) is not { State: InvitedMembership invited } found)
        {
            return (OpenInvitationError)PharmacyErrors.NoOpenInvitation(Id, membership);
        }

        found.Revoke(invited);
        Raise(new InvitationRevoked(Id, membership));
        return Unit.Value;
    }

    public Result<Unit, MembershipChangeError> EndMembership(
        MembershipIdentifier membership,
        Timestamp now)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Find(membership) is not { State: ActiveMembership active } found)
        {
            return PharmacyErrors.NoActiveMembership(Id, membership);
        }

        if (found.IsActiveManager && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return (MembershipChangeError)PharmacyErrors.LastManagerCannotLeave(Id);
        }

        found.End(active, now);
        Raise(new MembershipEnded(Id, membership, active.Person, now));
        return Unit.Value;
    }

    public Result<Unit, MembershipChangeError> ChangeMembership(
        MembershipIdentifier membership,
        JobFunction jobFunction,
        MembershipRole role)
    {
        Ensure.That(membership).IsNotNull();

        if (Find(membership) is not { State: ActiveMembership active } found)
        {
            return PharmacyErrors.NoActiveMembership(Id, membership);
        }

        if (found.IsActiveManager && role != MembershipRole.Manager && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return (MembershipChangeError)PharmacyErrors.LastManagerCannotLeave(Id);
        }

        if (found.JobFunction == jobFunction && found.Role == role) return Unit.Value;

        found.Change(jobFunction, role);
        Raise(new MembershipChanged(Id, membership, active.Person, active.Name, jobFunction, role, found.Version));
        return Unit.Value;
    }

    /// <summary>
    /// Releases the person for erasure (#115): ends their active membership here, refused with
    /// <see cref="LastManagerCannotLeave"/> while they are its last active manager, and revokes every open invitation to
    /// one of their addresses. It acts only where the person is or was a member (#513): in a pharmacy where they have no
    /// membership it changes nothing, so an invitation there to an address they share stays open. A refusal changes
    /// nothing.
    /// </summary>
    public Result<Unit, ErasureReleaseError> ReleaseForErasure(
        PersonIdentifier person,
        IReadOnlyCollection<EmailAddress> addresses,
        Timestamp now)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(addresses).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (!memberships.Any(m => m.IsOf(person))) return Unit.Value;

        if (MayReleaseForErasure(person) is ErasureReleaseError refused) return refused;

        if (ActiveMembershipOf(person) is { State: ActiveMembership active } member)
        {
            member.End(active, now);
            Raise(new MembershipEnded(Id, member.Id, person, now));
        }

        foreach (var invitation in memberships.Where(m => m.InvitesOneOf(addresses)))
        {
            if (invitation.State is not InvitedMembership invited) continue;

            invitation.Revoke(invited);
            Raise(new InvitationRevoked(Id, invitation.Id));
        }

        return Unit.Value;
    }

    /// <summary>
    /// Whether <see cref="ReleaseForErasure"/> would release the person here, without changing anything: refused with
    /// <see cref="LastManagerCannotLeave"/> while they are its last active manager. An erasure checks every pharmacy it
    /// touches first, so a refusal in one leaves the others as they were too.
    /// </summary>
    public Result<Unit, ErasureReleaseError> MayReleaseForErasure(PersonIdentifier person)
    {
        Ensure.That(person).IsNotNull();

        if (memberships.Any(m => m.IsOf(person) && m.IsActiveManager) && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return (ErasureReleaseError)PharmacyErrors.LastManagerCannotLeave(Id);
        }

        return Unit.Value;
    }

    /// <summary>
    /// Forgets the name and address of every ended membership of the person and of every revoked invitation to one of
    /// their addresses (#115), and answers the memberships it skipped because they are still invited or active. It acts
    /// only where the person is or was a member (#513): elsewhere it changes nothing and answers none. Another person's
    /// membership is never touched, even one holding one of the addresses.
    /// </summary>
    public IReadOnlyList<MembershipIdentifier> ForgetPerson(
        PersonIdentifier person,
        IReadOnlyCollection<EmailAddress> addresses)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(addresses).IsNotNull();

        if (!memberships.Any(m => m.IsOf(person))) return [];

        List<MembershipIdentifier> skipped = [];
        foreach (var membership in memberships.Where(m => m.IsOf(person) || m.InvitesOneOf(addresses)))
        {
            if (!membership.Forget())
            {
                skipped.Add(membership.Id);
            }
        }

        return skipped;
    }

    /// <summary>The person's active membership here, if they have one.</summary>
    public Membership? ActiveMembershipOf(PersonIdentifier person)
    {
        Ensure.That(person).IsNotNull();

        return memberships.SingleOrDefault(m => m.IsOf(person) && m.Status == MembershipStatus.Active);
    }

    /// <summary>
    /// The stored request time of this pharmacy's open invitation <paramref name="membership"/> when it lies a cooldown
    /// or more beyond <paramref name="now"/>; none for any other membership, status or instant. With every instance on
    /// the database's clock only a hand-edited row, or a database clock that moved back (a failover or a restore), stores
    /// one: it is not trusted, so the invitation may be renewed, and the caller reports it.
    /// </summary>
    public Timestamp? InvitationRequestedBeyondCooldown(
        MembershipIdentifier membership,
        Timestamp now,
        RenewCooldown cooldown)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();
        Ensure.That(cooldown).IsNotNull();

        if (Find(membership) is { State: InvitedMembership invited })
        {
            return invited.RequestedBeyondCooldown(now, cooldown);
        }

        return null;
    }

    /// <summary>
    /// The stored day of the invitation mail tally when it lies beyond tomorrow; none otherwise. With every instance on
    /// the database's clock only a hand-edited row, or a database clock that moved back (a failover or a restore),
    /// stores one: it is discarded and today's tally starts afresh, and the caller reports it.
    /// </summary>
    public UtcDay? InvitationMailDayBeyondTomorrow(Timestamp now)
    {
        Ensure.That(now).IsNotNull();

        return UtcDay.BeyondTomorrow(now, InvitationMailDay);
    }

    private Membership? Find(MembershipIdentifier id) => memberships.SingleOrDefault(m => m.Id == id);

    /// <summary>The start of the day after the counted one when its mails have reached the cap; none while another may be sent.</summary>
    private Timestamp? DailyCapReached(
        Timestamp now,
        DailyMailCap cap)
    {
        if (CountedDay(now) is { } counted && InvitationMailsThatDay.Value >= cap.Value) return counted.Next().Start;

        return null;
    }

    /// <summary>Counts one invitation mail toward the counted day's tally, or starts today's afresh when no stored day counts.</summary>
    private void CountInvitationMail(Timestamp now)
    {
        if (CountedDay(now) is not null)
        {
            InvitationMailsThatDay = InvitationMailsThatDay.Next();
            return;
        }

        InvitationMailsThatDay = InvitationMailCount.Zero.Next();
        InvitationMailDay = UtcDay.Of(now);
    }

    /// <summary>The stored day when its tally still counts (<see cref="UtcDay.CountingDay"/>).</summary>
    private UtcDay? CountedDay(Timestamp now) => UtcDay.CountingDay(now, InvitationMailDay);
}
