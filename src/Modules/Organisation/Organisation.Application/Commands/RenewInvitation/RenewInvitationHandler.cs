using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RenewInvitation;

/// <summary>Gives the open or expired invitation a fresh token valid for 14 more days, so the old link stops working. In the same commit it requests the new mail (InvitationMailRequestedV1), which the consumer sends. Within the invitation's cooldown, beyond the pharmacy's daily cap of invitation mails, within the address's cooldown (whichever pharmacy mailed it) or beyond the renewing manager's daily cap across their pharmacies it answers 429 with the instant it may renew, in that order, and commits nothing. While the invitation's address belongs to a person whose erasure is pending and who is or was a member of the pharmacy it answers 409 (<see cref="ErasurePending"/>, #513), checked after the capability and before anything is counted, with the address held first.</summary>
public sealed partial class RenewInvitationHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IInvitationRecipientStore recipients,
    IInvitationSenderStore senders,
    IOrganisationUnitOfWork unitOfWork,
    IDatabaseClock clock,
    InvitationMailLimits limits,
    RecipientAndSenderMailLimits recipientAndSenderLimits,
    ILogger<RenewInvitationHandler> logger)
    : ICommandHandler<RenewInvitation, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RenewInvitation command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        // A renewal mails the address again, as an invite does, so it is refused alike while its erasure is pending (#513).
        // A membership that is no open invitation is left to the pharmacy, which refuses it as before.
        var open = pharmacy.Memberships.SingleOrDefault(membership => membership.Id == command.Membership);
        if (open is { State: InvitedMembership { Email: var address } })
        {
            var held = await erasures.HoldAddressesAsync([address], cancellationToken);
            if (held is LostRace lostHold)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return PharmacyFailures.LostRace(lostHold, command.Pharmacy);
            }

            if (await erasures.IsPendingForAddressAsync(command.Pharmacy, address, cancellationToken))
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return ErasureFailures.Pending();
            }
        }

        // The whole operation (its mail limits, its request time and expiry) runs on the database's clock, which every
        // instance shares, so a clock days apart cannot lift or lock the limits (docs/adr/0004).
        var now = await clock.NowAsync(cancellationToken);
        InvitationMailClock.WarnWhenAhead(logger, pharmacy, now);
        InvitationMailClock.WarnWhenRequestedAhead(logger, pharmacy, command.Membership, now, limits.RenewCooldown);
        var changed = pharmacy.RenewInvitation(command.Membership, now, limits);
        if (changed is RenewInvitationError refused)
        {
            // Ends the transaction that holds the address now, as every refusal after the hold does (#513's review); with
            // no hold taken, there is nothing to roll back and this does nothing.
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.From(refused);
        }

        // Counted on the renewed membership's address and on the manager who renews, in the same commit as the pharmacy
        // (docs/adr/0004).
        if (pharmacy.Memberships.Single(membership => membership.Id == command.Membership).State is not InvitedMembership renewed)
        {
            throw new UnreachableException("A renewed invitation is open.");
        }

        var counted = await InvitationMailCounting.CountAsync(
            recipients,
            senders,
            recipientAndSenderLimits,
            logger,
            command.Pharmacy,
            renewed.Email,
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

        LogRenewed(logger, command.Pharmacy.Value, command.Membership.Value);
        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The invitation of membership {Membership} to pharmacy {Pharmacy} is renewed.")]
    private static partial void LogRenewed(
        ILogger logger,
        Guid pharmacy,
        Guid membership);
}
