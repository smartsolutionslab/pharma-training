using System.Diagnostics;
using System.Runtime.CompilerServices;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>A person's place in one pharmacy, from the invitation to the day they leave.</summary>
public sealed class Membership : Entity<MembershipIdentifier>
{
    private readonly List<InvitationLink> invitationLinks = [];

    private Membership(MembershipIdentifier id)
        : base(id)
    {
    }

    /// <summary>
    /// Where the membership stands, read from its row and written back to it. A row without what its status needs is one
    /// the Domain never writes, and reading its state throws.
    /// </summary>
    public MembershipState State
    {
        get => Status switch
        {
            MembershipStatus.Invited => new InvitedMembership(
                Stored(Email),
                Stored(InvitationExpiresAt),
                InvitationRequestedAt,
                InvitationMailedFor),
            MembershipStatus.Active => new ActiveMembership(
                Stored(Person),
                Stored(Name),
                Stored(Email),
                Stored(StartedAt)),
            MembershipStatus.Ended => new EndedMembership(
                Stored(Person),
                Name,
                Email,
                Stored(StartedAt),
                Stored(EndedAt)),
            MembershipStatus.Revoked => new RevokedMembership(Email),
            _ => throw new UnreachableException($"Membership {Id.Value} has the undefined status {Status}."),
        };

        private set => Status = value switch
        {
            InvitedMembership invited => Store(invited),
            ActiveMembership active => Store(active),
            EndedMembership ended => Store(ended),
            RevokedMembership revoked => Store(revoked),
        };
    }

    /// <summary>
    /// The links issued for the open invitation's current version, by their tokens' hashes; the tokens themselves are
    /// never kept. Each of them opens the invitation, since the invitee may hold any of their mails.
    /// </summary>
    public IReadOnlyList<InvitationLink> InvitationLinks => invitationLinks;

    /// <summary>The invitation's version: 1 at the invite, the next at each renewal. A founder, never invited, keeps 1, never mailed.</summary>
    public InvitationVersion InvitationVersion { get; private set; } = InvitationVersion.First;

    /// <summary>Which state of the membership this is: 1 from its start, the next at each change of job function or role.</summary>
    public MembershipVersion Version { get; private set; } = MembershipVersion.First;

    public JobFunction JobFunction { get; private set; }

    public MembershipRole Role { get; private set; }

    public MembershipStatus Status { get; private set; }

    internal bool IsActiveManager => Status == MembershipStatus.Active && Role == MembershipRole.Manager;

    // The lifecycle's columns, which EF Core reads and writes by these names (MembershipConfiguration); everyone else
    // reads State.
    private EmailAddress? Email { get; set; }

    private Timestamp? InvitationExpiresAt { get; set; }

    private Timestamp? InvitationRequestedAt { get; set; }

    private InvitationVersion? InvitationMailedFor { get; set; }

    private PersonIdentifier? Person { get; set; }

    private DisplayName? Name { get; set; }

    private Timestamp? StartedAt { get; set; }

    private Timestamp? EndedAt { get; set; }

    internal static Membership Invited(
        MembershipIdentifier id,
        EmailAddress email,
        JobFunction jobFunction,
        MembershipRole role,
        Timestamp now,
        Timestamp expiresAt) =>
        new(id)
        {
            JobFunction = jobFunction,
            Role = role,
            State = new InvitedMembership(email, expiresAt, now, MailedFor: null),
        };

    internal static Membership Founder(
        MembershipIdentifier id,
        EmailAddress email,
        PersonIdentifier person,
        DisplayName name,
        JobFunction jobFunction,
        Timestamp now) =>
        new(id)
        {
            JobFunction = jobFunction,
            Role = MembershipRole.Manager,
            State = new ActiveMembership(person, name, email, now),
        };

    /// <summary>Whether the membership is or was the person's.</summary>
    internal bool IsOf(PersonIdentifier person) => Person == person;

    /// <summary>Whether the membership holds the address; one whose person was erased holds none.</summary>
    internal bool Holds(EmailAddress email) => Email == email;

    /// <summary>Whether this is an invitation, open or revoked, to one of the addresses.</summary>
    internal bool InvitesOneOf(IReadOnlyCollection<EmailAddress> addresses) =>
        Person is null && Email is { } email && addresses.Contains(email);

    internal void Activate(
        InvitedMembership invited,
        PersonIdentifier person,
        DisplayName name,
        Timestamp now)
    {
        State = new ActiveMembership(person, name, invited.Email, now);
        invitationLinks.Clear(); // a used invitation's links never work again
    }

    internal void Revoke(InvitedMembership invited)
    {
        State = new RevokedMembership(invited.Email);
        invitationLinks.Clear();
    }

    internal void End(
        ActiveMembership active,
        Timestamp now) =>
        State = new EndedMembership(active.Person, active.Name, active.Email, active.StartedAt, now);

    /// <summary>
    /// Forgets the person's name and address (#115), and answers whether it did: an invited or active membership keeps
    /// them. The PersonIdentifier stays behind as the pseudonym.
    /// </summary>
    internal bool Forget()
    {
        switch (State)
        {
            case EndedMembership ended:
                State = ended with { Name = null, Email = null };
                return true;
            case RevokedMembership:
                State = new RevokedMembership(Email: null);
                return true;
            default:
                return false;
        }
    }

    internal void Change(
        JobFunction jobFunction,
        MembershipRole role)
    {
        JobFunction = jobFunction;
        Role = role;
        Version = Version.Next();
    }

    /// <summary>Whether one of the current version's links has this hash.</summary>
    internal bool Holds(InvitationTokenHash tokenHash) => invitationLinks.Any(link => link.Hash == tokenHash);

    /// <summary>Whether the current version holds as many links as it may (<see cref="Pharmacy.MaxInvitationLinksPerVersion"/>).</summary>
    internal bool HoldsMostLinks() => invitationLinks.Count >= Pharmacy.MaxInvitationLinksPerVersion;

    /// <summary>A link mailed now, beside the version's earlier ones, which keep working.</summary>
    internal void IssueLink(InvitationTokenHash tokenHash) => invitationLinks.Add(InvitationLink.From(tokenHash));

    /// <summary>Takes back the link with this hash, whose mail never left; answers whether the version held it.</summary>
    internal bool WithdrawLink(InvitationTokenHash tokenHash) => invitationLinks.RemoveAll(link => link.Hash == tokenHash) > 0;

    internal void RecordMailed(
        InvitedMembership invited,
        InvitationVersion version) =>
        State = invited with { MailedFor = version };

    internal void RenewInvitation(
        InvitedMembership invited,
        Timestamp now,
        Timestamp expiresAt)
    {
        invitationLinks.Clear(); // the old links stop working at once; the renewal's mail issues the new one
        State = invited with { RequestedAt = now, ExpiresAt = expiresAt };
        InvitationVersion = InvitationVersion.Next();
    }

    private MembershipStatus Store(InvitedMembership invited)
    {
        (Email, InvitationExpiresAt, InvitationRequestedAt, InvitationMailedFor) = invited;
        return MembershipStatus.Invited;
    }

    private MembershipStatus Store(ActiveMembership active)
    {
        (Person, Name, Email, StartedAt) = active;
        InvitationExpiresAt = null;
        return MembershipStatus.Active;
    }

    private MembershipStatus Store(EndedMembership ended)
    {
        (Person, Name, Email, StartedAt, EndedAt) = ended;
        return MembershipStatus.Ended;
    }

    private MembershipStatus Store(RevokedMembership revoked)
    {
        Email = revoked.Email;
        return MembershipStatus.Revoked;
    }

    private T Stored<T>(
        T? value,
        [CallerArgumentExpression(nameof(value))] string column = "")
        where T : class =>
        value ?? throw new UnreachableException($"Membership {Id.Value} is {Status} but holds no {column}.");
}
