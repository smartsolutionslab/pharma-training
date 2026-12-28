using Microsoft.Extensions.Logging;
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
public sealed partial class RequestErasureHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ErasureAlertSettings alerts,
    ILogger<RequestErasureHandler> logger)
    : ICommandHandler<RequestErasure, Result<RequestedErasure>>
{
    private readonly IPharmacyStore pharmacies = pharmacies;
    private readonly IErasureStore erasures = erasures;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ErasureAlertSettings alerts = alerts;
    private readonly ILogger<RequestErasureHandler> logger = logger;

    public async Task<Result<RequestedErasure>> HandleAsync(
        RequestErasure command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // Held in the erasure's lock order: the person, then their addresses, then the requester (#513).
        var personHeld = await erasures.HoldPersonAsync(command.Person, cancellationToken);
        if (personHeld is LostRace lostPerson)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(lostPerson);
        }

        // The pending erasure is the answer, even where a new request would now be refused.
        if (await erasures.FindPendingForAsync(command.Person, cancellationToken) is { } pending)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return new RequestedErasure(pending.Id, ErasureRequestOutcome.FoundPending);
        }

        var addresses = await pharmacies.AddressesOfAsync(command.Person, cancellationToken);
        var addressesHeld = await erasures.HoldAddressesAsync(addresses, cancellationToken);
        if (addressesHeld is LostRace lostAddresses)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(lostAddresses);
        }

        var touched = await pharmacies.LoadWithMemberAsync(command.Person, cancellationToken);

        foreach (var pharmacy in touched)
        {
            var releasable = pharmacy.MayReleaseForErasure(command.Person);
            if (releasable is ErasureReleaseError refused)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return ErasureFailures.From(refused);
            }
        }

        var now = Timestamp.From(time.GetUtcNow());
        foreach (var pharmacy in touched)
        {
            var released = pharmacy.ReleaseForErasure(command.Person, addresses, now);
            if (released is ErasureReleaseError refused)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return ErasureFailures.From(refused);
            }
        }

        foreach (var membershipEnded in touched.SelectMany(pharmacy => pharmacy.DomainEvents.OfType<MembershipEnded>()))
        {
            await unitOfWork.PublishAsync(membershipEnded.ToIntegrationEvent());
        }

        var erasure = Erasure.Request(ErasureIdentifier.New(), command.Person, command.By, now);
        erasures.Add(erasure);
        await unitOfWork.PublishAsync(new ErasureConfirmationMailRequestedV1(erasure.Id.Value, command.Person.Value));

        // The new erasure counts with the actor's others strictly inside the window; every one beyond the threshold alerts.
        // The requester is held until the commit, so two of their requests at once count one after the other and the later
        // one counts the earlier one's erasure: neither can stay below the threshold by missing the other.
        var requesterHeld = await erasures.HoldRequesterAsync(command.By, cancellationToken);
        if (requesterHeld is LostRace lostRequester)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(lostRequester);
        }

        var earlier = await erasures.CountRequestedByAsync(
            command.By,
            Timestamp.From(now.Value - alerts.Window),
            cancellationToken);
        var count = earlier.Next();
        if (count.Value > alerts.Threshold)
        {
            var erasureAlertMailRequested = new ErasureAlertMailRequestedV1(
                erasure.Id.Value,
                command.By.Value,
                now.Value,
                count.Value,
                alerts.Window);
            await unitOfWork.PublishAsync(erasureAlertMailRequested);
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace lostSave)
        {
            // TryCommitAsync only answers the lost race; ending the transaction, with its holds, is the handler's (#538's review).
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(lostSave);
        }

        LogRequested(logger, erasure.Id.Value);
        return new RequestedErasure(erasure.Id, ErasureRequestOutcome.Logged);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Erasure {Erasure} is requested.")]
    private static partial void LogRequested(
        ILogger logger,
        Guid erasure);
}
