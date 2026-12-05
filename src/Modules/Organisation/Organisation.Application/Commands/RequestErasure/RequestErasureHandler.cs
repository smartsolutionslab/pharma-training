using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RequestErasure;

/// <summary>
/// Answers the person's pending erasure, if there is one, before any pharmacy is read: no second erasure and no second
/// mail (#514). Otherwise, in the pharmacies where the person is or was a member and only there (#513), it ends their
/// active memberships and revokes the open invitations to their addresses, refused while they are the last active
/// manager of a pharmacy; an invitation to one of the addresses elsewhere (a shared mailbox) stays open. The person is
/// held before their pending erasure is looked up, and each of their addresses before any pharmacy is read, so an
/// acceptance, registration or invitation of them commits before this request reads or after it commits, never in
/// between; every refusal after a hold rolls back at once. It logs the erasure and requests its confirmation mail, all
/// in one commit. Every pharmacy is checked before any is changed, so a refusal leaves each of them as it was. Names and addresses stay until
/// the confirmation is mailed (<see cref="Consumers.ErasureConfirmationMailRequestedV1Consumer"/>). The new erasure is
/// counted with the actor's others in the alert's window, and beyond the threshold the owner's alert is requested in the
/// same commit (<see cref="ErasureAlertMailRequestedV1"/>, #514): an alert, never a limit.
/// </summary>
public sealed class RequestErasureHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ErasureAlertSettings alerts)
    : ICommandHandler<RequestErasure, Result<RequestedErasure, ApiError>>
{
    private readonly IPharmacyStore pharmacies = pharmacies;
    private readonly IErasureStore erasures = erasures;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ErasureAlertSettings alerts = alerts;

    public async Task<Result<RequestedErasure, ApiError>> HandleAsync(
        RequestErasure command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // Held in the erasure's lock order: the person, then their addresses, then the requester (#513).
        var personHeld = await erasures.HoldPersonAsync(command.Person, cancellationToken);
        if (personHeld.IsFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(personHeld.Error));
        }

        // The pending erasure is the answer, even where a new request would now be refused.
        var pending = await erasures.FindPendingForAsync(command.Person, cancellationToken);
        if (pending.HasValue)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Success(new RequestedErasure(pending.Value.Id.Value, Created: false));
        }

        var addresses = await pharmacies.AddressesOfAsync(command.Person, cancellationToken);
        var addressesHeld = await erasures.HoldAddressesAsync(addresses, cancellationToken);
        if (addressesHeld.IsFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(addressesHeld.Error));
        }

        var touched = await pharmacies.LoadWithMemberAsync(command.Person, cancellationToken);

        foreach (var pharmacy in touched)
        {
            var releasable = pharmacy.MayReleaseForErasure(command.Person);
            if (releasable.IsFailure)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Failure(Refusal(releasable.Error));
            }
        }

        var now = Timestamp.From(time.GetUtcNow());
        foreach (var pharmacy in touched)
        {
            var released = pharmacy.ReleaseForErasure(command.Person, addresses, now);
            if (released.IsFailure)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Failure(Refusal(released.Error));
            }
        }

        foreach (var membershipEnded in touched.SelectMany(pharmacy => pharmacy.DomainEvents.OfType<MembershipEnded>()))
        {
            await unitOfWork.PublishAsync(membershipEnded.ToIntegrationEvent());
        }

        var erasure = Erasure.Request(ErasureId.New(), command.Person, command.By, now);
        erasures.Add(erasure);
        await unitOfWork.PublishAsync(new ErasureConfirmationMailRequestedV1(erasure.Id.Value, command.Person.Value));

        // The new erasure counts with the actor's others strictly inside the window; every one beyond the threshold alerts.
        // The requester is held until the commit, so two of their requests at once count one after the other and the later
        // one counts the earlier one's erasure: neither can stay below the threshold by missing the other.
        var requesterHeld = await erasures.HoldRequesterAsync(command.By, cancellationToken);
        if (requesterHeld.IsFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(requesterHeld.Error));
        }

        var count = await erasures.CountRequestedByAsync(
            command.By,
            Timestamp.From(now.Value - alerts.Window),
            cancellationToken) + 1;
        if (count > alerts.Threshold)
        {
            await unitOfWork.PublishAsync(new ErasureAlertMailRequestedV1(
                erasure.Id.Value,
                command.By.Value,
                now.Value,
                count,
                alerts.Window));
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // TryCommitAsync only answers the lost race; ending the transaction, with its holds, is the handler's (#538's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(saved.Error));
        }

        return Success(new RequestedErasure(erasure.Id.Value, Created: true));
    }

    /// <summary>The last-manager refusal is the erasure's own; any other refusal is mapped as the pharmacies map it.</summary>
    private static ApiError Refusal(DomainError error)
    {
        if (error is LastManagerCannotLeave) return ErasureFailures.LastManager();

        return PharmacyFailures.From(error);
    }
}
