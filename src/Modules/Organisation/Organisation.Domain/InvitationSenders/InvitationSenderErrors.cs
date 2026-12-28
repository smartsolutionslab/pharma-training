using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;

/// <summary>
/// Everything the InvitationSender aggregate refuses, each with its own code; the Application maps them to an
/// ApiError. Each factory returns its operation's union.
/// </summary>
public static class InvitationSenderErrors
{
    /// <summary>Requesting an invitation mail beyond the sender's daily cap, before <paramref name="retryAt"/>, refused at <paramref name="refusedAt"/>.</summary>
    public static SenderMailError TooManyToday(
        PersonIdentifier sender,
        Timestamp retryAt,
        Timestamp refusedAt) => new TooManyInvitationsSentToday(sender, retryAt, refusedAt);
}
