using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RevokeInvitation;

/// <summary>Withdraws the open invitation: its link stops working and the address may be invited again.</summary>
public sealed class RevokeInvitationHandler(
    IPharmacyStore pharmacies,
    IOrganisationUnitOfWork unitOfWork)
    : ICommandHandler<RevokeInvitation, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RevokeInvitation command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy.Value);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        var changed = pharmacy.RevokeInvitation(command.Membership);
        if (changed is OpenInvitationError refused) return PharmacyFailures.From(refused);

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return PharmacyFailures.LostRace(race, command.Pharmacy.Value);

        return Unit.Value;
    }
}
