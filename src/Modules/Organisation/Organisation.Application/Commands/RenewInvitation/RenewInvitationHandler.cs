using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RenewInvitation;

/// <summary>Gives the open or expired invitation a fresh token valid for 14 more days, so the old link stops working. In the same commit it requests the new mail (InvitationMailRequestedV1), which the consumer sends. Within the invitation's cooldown, beyond the pharmacy's daily cap of invitation mails, within the address's cooldown (whichever pharmacy mailed it) or beyond the renewing manager's daily cap across their pharmacies it answers 429 with the instant it may renew, in that order, and commits nothing. While the invitation's address belongs to a person whose erasure is pending and who is or was a member of the pharmacy it answers 409 (<see cref="ErasurePending"/>, #513), checked after the capability and before anything is counted, with the address held first.</summary>
public sealed class RenewInvitationHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IInvitationRecipientStore recipients,
    IInvitationSenderStore senders,
    IOrganisationUnitOfWork unitOfWork,
    IDatabaseClock clock,
    InvitationMailLimits limits,
    RecipientAndSenderMailLimits recipientAndSenderLimits,
    ILogger<RenewInvitationHandler> logger)
    : ICommandHandler<RenewInvitation, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        RenewInvitation command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await pharmacies.LoadAsync(command.Pharmacy, cancellationToken);
        if (!found.HasValue) return Failure(PharmacyFailures.NotFound(command.Pharmacy.Value));

        var pharmacy = found.Value;
        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access.IsFailure) return Failure(access.Error);

        // A renewal mails the address again, as an invite does, so it is refused alike while its erasure is pending (#513).
        // A membership that is no open invitation is left to the pharmacy, which refuses it as before.
        var open = pharmacy.Memberships.SingleOrDefault(membership => membership.Id == command.Membership);
        if (open is { Status: MembershipStatus.Invited, Email: { } address })
        {
            var held = await erasures.HoldAddressesAsync([address], cancellationToken);
            if (held.IsFailure)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Failure(PharmacyFailures.LostRace(held.Error, command.Pharmacy.Value));
            }

            if (await erasures.IsPendingForAddressAsync(command.Pharmacy, address, cancellationToken))
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Failure(ErasureFailures.Pending());
            }
        }

        // The whole operation (its mail limits, its request time and expiry) runs on the database's clock, which every
        // instance shares, so a clock days apart cannot lift or lock the limits (docs/adr/0004).
        var now = await clock.NowAsync(cancellationToken);
        InvitationMailClock.WarnWhenAhead(logger, pharmacy, now);
        InvitationMailClock.WarnWhenRequestedAhead(logger, pharmacy, command.Membership, now, limits.RenewCooldown);
        var changed = pharmacy.RenewInvitation(command.Membership, now, limits);
        if (changed.IsFailure)
        {
            // Ends the transaction that holds the address now, as every refusal after the hold does (#513's review); with
            // no hold taken, there is nothing to roll back and this does nothing.
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(PharmacyFailures.From(changed.Error));
        }

        // Counted on the renewed membership's address and on the manager who renews, in the same commit as the pharmacy
        // (docs/adr/0004).
        var renewed = pharmacy.Memberships.Single(membership => membership.Id == command.Membership);
        // An open invitation always holds its address; only an erasure forgets one, and only of a closed membership.
        var counted = await InvitationMailCounting.CountAsync(
            recipients,
            senders,
            recipientAndSenderLimits,
            logger,
            command.Pharmacy,
            renewed.Email!,
            command.By,
            now,
            cancellationToken);
        if (counted.IsFailure)
        {
            // Ends the transaction the count opened now, so a request waiting for a row it held goes on at once rather
            // than when the scope disposes the context (docs/adr/0004).
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(counted.Error);
        }

        foreach (var requested in pharmacy.DomainEvents.OfType<MemberInvited>())
        {
            // Saved with the invitation in the same commit; the consumer issues the link and mails it (docs/adr/0004).
            await unitOfWork.PublishAsync(requested.ToIntegrationEvent());
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // TryCommitAsync only answers the lost race; ending the transaction, with its holds, is the handler's (#538's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(PharmacyFailures.LostRace(saved.Error, command.Pharmacy.Value));
        }

        return Success(Unit.Value);
    }
}
