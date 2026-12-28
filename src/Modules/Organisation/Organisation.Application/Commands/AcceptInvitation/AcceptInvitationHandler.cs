using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;

/// <summary>
/// Finds the pharmacy whose open invitation holds the token's hash, starts the membership and announces it
/// (MembershipStartedV1) in the same commit. The link dies with that commit; a save that lost a race saves and
/// announces nothing (docs/adr/0002, docs/adr/0004). The expiry is checked on the database's clock, which stamped it, so
/// a host whose clock is off neither accepts a run-out invitation nor refuses an open one; that instant also starts the
/// membership. While the person's erasure is pending it answers 409 (<see cref="ErasurePending"/>, #513), before the link
/// is looked up; the person is held first, so their erasure request and this acceptance commit one after the other.
/// </summary>
public sealed partial class AcceptInvitationHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    IDatabaseClock clock,
    ILogger<AcceptInvitationHandler> logger)
    : ICommandHandler<AcceptInvitation, Result<PharmacyIdentifier>>
{
    public async Task<Result<PharmacyIdentifier>> HandleAsync(
        AcceptInvitation command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // Before the link is looked up, so an unverified account learns nothing about it.
        if (command.Email.Verification != EmailVerification.Verified) return PharmacyFailures.EmailNotVerified();

        // Before the link is looked up too, so the refusal reveals nothing about it (#513).
        var held = await erasures.HoldPersonAsync(command.Person, cancellationToken);
        if (held is LostRace lostHold)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.InvitationLostRace(lostHold);
        }

        if (await erasures.FindPendingForAsync(command.Person, cancellationToken) is not null)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.Pending();
        }

        var found = await pharmacies.LoadByInvitationAsync(InvitationTokenHash.Of(command.Token), cancellationToken);
        // Every refusal after the hold ends the transaction that holds the person at once (#513's review).
        if (found is not { } pharmacy)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.InvitationLinkNotFound();
        }

        // Read only once the link is found, so an unverified account or an unknown link costs no clock read.
        var now = await clock.NowAsync(cancellationToken);
        var accepted = pharmacy.AcceptInvitation(command.Token, command.Person, command.Name, command.Email.Value, now);
        if (accepted is AcceptInvitationError refused)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.From(refused);
        }

        // Saving clears the domain events, so what is logged after the commit is taken before it.
        var starts = pharmacy.DomainEvents.OfType<MembershipStarted>().ToList();
        foreach (var started in starts)
        {
            await unitOfWork.PublishAsync(started.ToIntegrationEvent());
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace lostSave)
        {
            // TryCommitAsync only answers the lost race; ending the transaction, with its holds, is the handler's (#538's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return PharmacyFailures.InvitationLostRace(lostSave);
        }

        foreach (var started in starts)
        {
            LogAccepted(logger, started.Pharmacy.Value, started.Membership.Value);
        }

        return pharmacy.Id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The invitation of membership {Membership} to pharmacy {Pharmacy} is accepted.")]
    private static partial void LogAccepted(
        ILogger logger,
        Guid pharmacy,
        Guid membership);
}
