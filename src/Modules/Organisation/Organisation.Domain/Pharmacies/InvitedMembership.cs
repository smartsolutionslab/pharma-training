namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>An invitation nobody has accepted yet, open or run out.</summary>
/// <param name="Email">The invited address.</param>
/// <param name="ExpiresAt">Until when its links work.</param>
/// <param name="RequestedAt">When its newest mail was requested; none for one from before that was kept.</param>
/// <param name="MailedFor">The invitation version whose mail was sent, if any; a version that is mailed is not mailed again.</param>
public sealed record InvitedMembership(
    EmailAddress Email,
    Timestamp ExpiresAt,
    Timestamp? RequestedAt,
    InvitationVersion? MailedFor)
{
    /// <summary>
    /// The instant from which the invitation may be renewed again; none while no mail was ever requested, and none when
    /// the stored request time lies a cooldown or more beyond <paramref name="now"/>, which is not trusted (the recipient
    /// rule's predicate, docs/adr/0004), so no faulty instant blocks renewing for more than two cooldowns.
    /// </summary>
    internal Timestamp? RenewableFrom(
        Timestamp now,
        RenewCooldown cooldown)
    {
        if (RequestedAt is { } requestedAt && requestedAt < now.Plus(cooldown.Value))
        {
            return requestedAt.Plus(cooldown.Value);
        }

        return null;
    }

    /// <summary>The stored request time when it lies a cooldown or more beyond <paramref name="now"/>; none otherwise.</summary>
    internal Timestamp? RequestedBeyondCooldown(
        Timestamp now,
        RenewCooldown cooldown)
    {
        if (RequestedAt is { } requestedAt && requestedAt >= now.Plus(cooldown.Value)) return requestedAt;

        return null;
    }
}
