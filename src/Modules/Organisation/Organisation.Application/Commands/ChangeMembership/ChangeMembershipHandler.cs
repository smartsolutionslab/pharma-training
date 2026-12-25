using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.ChangeMembership;

/// <summary>
/// Changes the membership's job function and role and announces it (MembershipChangedV1) in the same commit; a save
/// that lost a race saves and announces nothing (docs/adr/0002, docs/adr/0015).
/// </summary>
public sealed class ChangeMembershipHandler(
    IPharmacyStore pharmacies,
    IOrganisationUnitOfWork unitOfWork)
    : ICommandHandler<ChangeMembership, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        ChangeMembership command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy.Value);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        var changed = pharmacy.ChangeMembership(command.Membership, command.JobFunction, command.Role);
        if (changed is MembershipChangeError refused) return PharmacyFailures.From(refused);

        foreach (var change in pharmacy.DomainEvents.OfType<MembershipChanged>())
        {
            await unitOfWork.PublishAsync(change.ToIntegrationEvent());
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return PharmacyFailures.LostRace(race, command.Pharmacy.Value);

        return Unit.Value;
    }
}
