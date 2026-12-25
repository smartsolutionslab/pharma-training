using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>
/// A pharmacy with its memberships. They live inside the aggregate because two rules need all of them at once:
/// there is always at least one active manager, and a person or address is active or invited at most once.
/// </summary>
public sealed class Pharmacy : AggregateRoot<PharmacyId>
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
        PharmacyId id,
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
        PharmacyId id,
        PharmacyName name,
        MembershipId founderMembership,
        PersonId founder,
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
    public Result<MembershipId, InviteError> Invite(
        MembershipId id,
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

        if (memberships.Any(m => m.Email == email && m.Status is MembershipStatus.Invited or MembershipStatus.Active))
        {
            return Failure(PharmacyErrors.AlreadyMemberOrInvited(Id, email));
        }

        var tomorrow = DailyCapReached(now, limits.DailyMailCap);
        if (tomorrow.HasValue)
        {
            return Failure<InviteError>(PharmacyErrors.TooManyInvitationsToday(Id, tomorrow.Value, now));
        }

        var expiresAt = now.PlusDays(InvitationValidityDays);
        CountInvitationMail(now);
        memberships.Add(Membership.Invited(id, email, jobFunction, role, now, expiresAt));
        Raise(new MemberInvited(Id, id, expiresAt));
        return Success(id);
    }

    /// <summary>
    /// Renews an invitation that is still open or has run out: its next version, valid for 14 days from now, and every
    /// earlier link stops working at once. Its new mail issues the new link. It is refused within the cooldown since
    /// the invitation's latest mail request, and once the pharmacy's daily cap is reached.
    /// </summary>
    public Result<Unit, RenewInvitationError> RenewInvitation(
        MembershipId membership,
        Timestamp now,
        InvitationMailLimits limits)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();
        Ensure.That(limits).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Invited } invited)
        {
            return Failure<RenewInvitationError>(PharmacyErrors.NoOpenInvitation(Id, membership));
        }

        var renewableFrom = invited.RenewableFrom(now, limits.RenewCooldown);
        if (renewableFrom.HasValue && now < renewableFrom.Value)
        {
            return Failure(PharmacyErrors.InvitationRenewedTooSoon(Id, membership, renewableFrom.Value, now));
        }

        var tomorrow = DailyCapReached(now, limits.DailyMailCap);
        if (tomorrow.HasValue)
        {
            return Failure<RenewInvitationError>(PharmacyErrors.TooManyInvitationsToday(Id, tomorrow.Value, now));
        }

        var expiresAt = now.PlusDays(InvitationValidityDays);
        CountInvitationMail(now);
        invited.RenewInvitation(now, expiresAt);
        Raise(new MemberInvited(Id, membership, expiresAt));
        return Success(Unit.Value);
    }

    /// <summary>
    /// Issues a link of an open invitation that has not run out: the token's hash joins those issued for the current
    /// version, which keep working, up to <see cref="MaxInvitationLinksPerVersion"/>. Answers its expiry.
    /// </summary>
    public Result<Timestamp, IssueInvitationLinkError> IssueInvitationLink(
        MembershipId membership,
        InvitationToken token,
        Timestamp now)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(token).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Invited, InvitationExpiresAt: { } expiresAt } invited)
        {
            return Failure<IssueInvitationLinkError>(PharmacyErrors.NoOpenInvitation(Id, membership));
        }

        // A link that would be dead on arrival is never issued; the manager renews a lapsed invitation.
        if (expiresAt < now) return Failure<IssueInvitationLinkError>(PharmacyErrors.InvitationExpired(Id, membership));

        if (invited.HoldsMostLinks()) return Failure(PharmacyErrors.InvitationLinkLimitReached(Id, membership));

        invited.IssueLink(InvitationTokenHash.Of(token));
        Raise(new InvitationLinkIssued(Id, membership));
        return Success(expiresAt);
    }

    /// <summary>
    /// Takes back a link whose mail never reached the mail server, so it neither opens the invitation nor counts towards
    /// <see cref="MaxInvitationLinksPerVersion"/>. A link the invitation no longer holds (it was renewed, accepted or
    /// revoked since) is already gone: nothing changes then.
    /// </summary>
    public Result<Unit, OpenInvitationError> WithdrawInvitationLink(
        MembershipId membership,
        InvitationToken token)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(token).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Invited } invited)
        {
            return Failure<OpenInvitationError>(PharmacyErrors.NoOpenInvitation(Id, membership));
        }

        if (invited.WithdrawLink(InvitationTokenHash.Of(token)))
        {
            Raise(new InvitationLinkWithdrawn(Id, membership));
        }

        return Success(Unit.Value);
    }

    /// <summary>
    /// Records that the mail of the open invitation's version was sent, so a redelivery of its request does not mail it
    /// again. A version that is no longer the open one (renewed, accepted or revoked since) is refused.
    /// </summary>
    public Result<Unit, OpenInvitationError> RecordInvitationMailed(
        MembershipId membership,
        InvitationVersion version)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(version).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Invited } invited || invited.InvitationVersion != version)
        {
            return Failure<OpenInvitationError>(PharmacyErrors.NoOpenInvitation(Id, membership));
        }

        invited.RecordMailed(version);
        Raise(new InvitationMailed(Id, membership, version));
        return Success(Unit.Value);
    }

    /// <param name="token">The secret from the invitation link.</param>
    /// <param name="person">The person accepting, as Keycloak knows them.</param>
    /// <param name="name">The name the person goes by in Keycloak.</param>
    /// <param name="email">The address Keycloak verified for the person; it must be the invited one.</param>
    /// <param name="now">The moment of accepting.</param>
    public Result<Unit, AcceptInvitationError> AcceptInvitation(
        InvitationToken token,
        PersonId person,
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
        if (memberships.SingleOrDefault(m => m.Status == MembershipStatus.Invited && m.Holds(hash)) is not { } invited)
        {
            return Failure(PharmacyErrors.InvitationNotFound(Id));
        }

        if (invited.InvitationExpiresAt! < now) return Failure(PharmacyErrors.AcceptedAfterExpiry(Id, invited.Id));

        if (invited.Email != email) return Failure(PharmacyErrors.InvitationForAnotherAddress(Id, invited.Id));

        if (memberships.Any(m => m.Person == person && m.Status == MembershipStatus.Active))
        {
            return Failure(PharmacyErrors.PersonAlreadyMember(Id, person));
        }

        invited.Activate(person, name, now);
        Raise(new MembershipStarted(Id, invited.Id, person, name, invited.JobFunction, invited.Role, now));
        return Success(Unit.Value);
    }

    public Result<Unit, OpenInvitationError> RevokeInvitation(MembershipId membership)
    {
        Ensure.That(membership).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Invited } invited)
        {
            return Failure<OpenInvitationError>(PharmacyErrors.NoOpenInvitation(Id, membership));
        }

        invited.Revoke();
        Raise(new InvitationRevoked(Id, membership));
        return Success(Unit.Value);
    }

    public Result<Unit, MembershipChangeError> EndMembership(
        MembershipId membership,
        Timestamp now)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Active } active)
        {
            return Failure(PharmacyErrors.NoActiveMembership(Id, membership));
        }

        if (active.IsActiveManager && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return Failure<MembershipChangeError>(PharmacyErrors.LastManagerCannotLeave(Id));
        }

        active.End(now);
        Raise(new MembershipEnded(Id, membership, active.Person!, now));
        return Success(Unit.Value);
    }

    public Result<Unit, MembershipChangeError> ChangeMembership(
        MembershipId membership,
        JobFunction jobFunction,
        MembershipRole role)
    {
        Ensure.That(membership).IsNotNull();

        if (Find(membership) is not { Status: MembershipStatus.Active } active)
        {
            return Failure(PharmacyErrors.NoActiveMembership(Id, membership));
        }

        if (active.IsActiveManager && role != MembershipRole.Manager && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return Failure<MembershipChangeError>(PharmacyErrors.LastManagerCannotLeave(Id));
        }

        if (active.JobFunction == jobFunction && active.Role == role) return Success(Unit.Value);

        active.Change(jobFunction, role);
        Raise(new MembershipChanged(Id, membership, active.Person!, active.Name!, jobFunction, role, active.Version));
        return Success(Unit.Value);
    }

    /// <summary>
    /// Releases the person for erasure (#115): ends their active membership here, refused with
    /// <see cref="LastManagerCannotLeave"/> while they are its last active manager, and revokes every open invitation to
    /// one of their addresses. It acts only where the person is or was a member (#513): in a pharmacy where they have no
    /// membership it changes nothing, so an invitation there to an address they share stays open. A refusal changes
    /// nothing.
    /// </summary>
    public Result<Unit, ErasureReleaseError> ReleaseForErasure(
        PersonId person,
        IReadOnlyCollection<EmailAddress> addresses,
        Timestamp now)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(addresses).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (!memberships.Any(m => m.Person == person)) return Success(Unit.Value);

        var releasable = MayReleaseForErasure(person);
        if (releasable.IsFailure) return releasable;

        var active = memberships.SingleOrDefault(m => m.Person == person && m.Status == MembershipStatus.Active);
        if (active is not null)
        {
            active.End(now);
            Raise(new MembershipEnded(Id, active.Id, person, now));
        }

        foreach (var invited in memberships.Where(m => m.Status == MembershipStatus.Invited && m.Email is { } email && addresses.Contains(email)))
        {
            invited.Revoke();
            Raise(new InvitationRevoked(Id, invited.Id));
        }

        return Success(Unit.Value);
    }

    /// <summary>
    /// Whether <see cref="ReleaseForErasure"/> would release the person here, without changing anything: refused with
    /// <see cref="LastManagerCannotLeave"/> while they are its last active manager. An erasure checks every pharmacy it
    /// touches first, so a refusal in one leaves the others as they were too.
    /// </summary>
    public Result<Unit, ErasureReleaseError> MayReleaseForErasure(PersonId person)
    {
        Ensure.That(person).IsNotNull();

        if (memberships.Any(m => m.Person == person && m.IsActiveManager) && memberships.Count(m => m.IsActiveManager) == 1)
        {
            return Failure<ErasureReleaseError>(PharmacyErrors.LastManagerCannotLeave(Id));
        }

        return Success(Unit.Value);
    }

    /// <summary>
    /// Forgets the name and address of every ended membership of the person and of every revoked invitation to one of
    /// their addresses (#115), and answers the memberships it skipped because they are still invited or active. It acts
    /// only where the person is or was a member (#513): elsewhere it changes nothing and answers none. Another person's
    /// membership is never touched, even one holding one of the addresses.
    /// </summary>
    public IReadOnlyList<MembershipId> ForgetPerson(
        PersonId person,
        IReadOnlyCollection<EmailAddress> addresses)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(addresses).IsNotNull();

        if (!memberships.Any(m => m.Person == person)) return [];

        List<MembershipId> skipped = [];
        foreach (var membership in memberships.Where(m => m.Person == person || (m.Person is null && m.Email is { } email && addresses.Contains(email))))
        {
            if (membership.Status is not (MembershipStatus.Ended or MembershipStatus.Revoked))
            {
                skipped.Add(membership.Id);
            }
            else
            {
                membership.Forget();
            }
        }

        return skipped;
    }

    /// <summary>The person's active membership here, if they have one.</summary>
    public Option<Membership> ActiveMembershipOf(PersonId person)
    {
        Ensure.That(person).IsNotNull();

        if (memberships.SingleOrDefault(m => m.Person == person && m.Status == MembershipStatus.Active) is { } found)
        {
            return Option<Membership>.Some(found);
        }

        return Option<Membership>.None;
    }

    /// <summary>
    /// The stored request time of this pharmacy's open invitation <paramref name="membership"/> when it lies a cooldown
    /// or more beyond <paramref name="now"/>; none for any other membership, status or instant. With every instance on
    /// the database's clock only a hand-edited row, or a database clock that moved back (a failover or a restore), stores
    /// one: it is not trusted, so the invitation may be renewed, and the caller reports it.
    /// </summary>
    public Option<Timestamp> InvitationRequestedBeyondCooldown(
        MembershipId membership,
        Timestamp now,
        RenewCooldown cooldown)
    {
        Ensure.That(membership).IsNotNull();
        Ensure.That(now).IsNotNull();
        Ensure.That(cooldown).IsNotNull();

        if (Find(membership) is { Status: MembershipStatus.Invited } invited)
        {
            return invited.RequestedBeyondCooldown(now, cooldown);
        }

        return Option<Timestamp>.None;
    }

    /// <summary>
    /// The stored day of the invitation mail tally when it lies beyond tomorrow; none otherwise. With every instance on
    /// the database's clock only a hand-edited row, or a database clock that moved back (a failover or a restore),
    /// stores one: it is discarded and today's tally starts afresh, and the caller reports it.
    /// </summary>
    public Option<UtcDay> InvitationMailDayBeyondTomorrow(Timestamp now)
    {
        Ensure.That(now).IsNotNull();

        return UtcDay.BeyondTomorrow(now, InvitationMailDay);
    }

    private Membership? Find(MembershipId id) => memberships.SingleOrDefault(m => m.Id == id);

    /// <summary>The start of the day after the counted one when its mails have reached the cap; none while another may be sent.</summary>
    private Option<Timestamp> DailyCapReached(
        Timestamp now,
        DailyMailCap cap)
    {
        var counted = CountedDay(now);
        if (counted.HasValue && InvitationMailsThatDay.Value >= cap.Value)
        {
            return Option<Timestamp>.Some(counted.Value.Next().Start);
        }

        return Option<Timestamp>.None;
    }

    /// <summary>Counts one invitation mail toward the counted day's tally, or starts today's afresh when no stored day counts.</summary>
    private void CountInvitationMail(Timestamp now)
    {
        var counted = CountedDay(now);
        if (counted.HasValue)
        {
            InvitationMailsThatDay = InvitationMailsThatDay.Next();
            return;
        }

        InvitationMailsThatDay = InvitationMailCount.Zero.Next();
        InvitationMailDay = UtcDay.Of(now);
    }

    /// <summary>The stored day when its tally still counts (<see cref="UtcDay.CountingDay"/>).</summary>
    private Option<UtcDay> CountedDay(Timestamp now) => UtcDay.CountingDay(now, InvitationMailDay);
}
