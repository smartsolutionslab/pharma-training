using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.InviteMember;

/// <summary>
/// Invites the address and, in the same commit, requests its mail (InvitationMailRequestedV1) on the host's durable
/// local queue; the consumer issues the link and mails it, so nothing after the commit depends on the request. Beyond
/// the pharmacy's daily cap of invitation mails, within the address's cooldown (whichever pharmacy mailed it) or beyond
/// the sender's daily cap across their pharmacies it answers 429 with the instant it may invite again, in that order,
/// and commits nothing. While the address belongs to a person whose erasure is pending and who is or was a member of the
/// pharmacy it answers 409 (<see cref="ErasurePending"/>, #513), checked after the capability and before anything is
/// counted; the address is held first, so an erasure request of it and this invitation commit one after the other.
/// </summary>
public sealed partial class InviteMemberHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IInvitationRecipientStore recipients,
    IInvitationSenderStore senders,
    IOrganisationUnitOfWork unitOfWork,
    IDatabaseClock clock,
    InvitationMailLimits limits,
    RecipientAndSenderMailLimits recipientAndSenderLimits,
    ILogger<InviteMemberHandler> logger)
    : ICommandHandler<InviteMember, Result<MembershipIdentifier>>
{
    public async Task<Result<MembershipIdentifier>> HandleAsync(
        InviteMember command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        // Held before the lookup and before the recipient and sender rows, in the erasure's lock order (#513).
        var held = await erasures.HoldAddressesAsync([command.Email], cancellationToken);
        if (held is LostRace lostHold)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.LostRace(lostHold, command.Pharmacy);
        }

        if (await erasures.IsPendingForAddressAsync(command.Pharmacy, command.Email, cancellationToken))
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.Pending();
        }

        // The whole operation (its mail limits, its request time and expiry) runs on the database's clock, which every
        // instance shares, so a clock days apart cannot lift or lock the limits (docs/adr/0004).
        var now = await clock.NowAsync(cancellationToken);
        InvitationMailClock.WarnWhenAhead(logger, pharmacy, now);
        var membership = MembershipIdentifier.New();
        var invited = pharmacy.Invite(
            membership,
            command.Email,
            command.JobFunction,
            command.Role,
            now,
            limits);
        if (invited is InviteError refused)
        {
            // Ends the transaction that holds the address now, as every refusal after the hold does (#513's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.From(refused);
        }

        // Counted on the address and the sender in the same commit as the pharmacy (docs/adr/0004).
        var counted = await InvitationMailCounting.CountAsync(
            recipients,
            senders,
            recipientAndSenderLimits,
            logger,
            command.Pharmacy,
            command.Email,
            command.By,
            now,
            cancellationToken);
        if (counted is ApiError limited)
        {
            // Ends the transaction the count opened now, so a request waiting for a row it held goes on at once rather
            // than when the scope disposes the context (docs/adr/0004).
            await unitOfWork.RollbackAsync(cancellationToken);
            return limited;
        }

        foreach (var requested in pharmacy.DomainEvents.OfType<MemberInvited>())
        {
            // Saved with the invitation in the same commit; the consumer issues the link and mails it (docs/adr/0004).
            await unitOfWork.PublishAsync(requested.ToIntegrationEvent());
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace lostSave)
        {
            // TryCommitAsync only answers the lost race; ending the transaction, with its holds, is the handler's (#538's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.LostRace(lostSave, command.Pharmacy);
        }

        LogInvited(logger, command.Pharmacy.Value, membership.Value);
        return membership;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Membership {Membership} is invited to pharmacy {Pharmacy}.")]
    private static partial void LogInvited(
        ILogger logger,
        Guid pharmacy,
        Guid membership);
}
