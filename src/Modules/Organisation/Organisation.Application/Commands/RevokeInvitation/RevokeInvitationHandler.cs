using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RevokeInvitation;

/// <summary>Withdraws the open invitation: its link stops working and the address may be invited again.</summary>
public sealed partial class RevokeInvitationHandler(
    IPharmacyStore pharmacies,
    IOrganisationUnitOfWork unitOfWork,
    ILogger<RevokeInvitationHandler> logger)
    : ICommandHandler<RevokeInvitation, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RevokeInvitation command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        var changed = pharmacy.RevokeInvitation(command.Membership);
        if (changed is OpenInvitationError refused) return PharmacyFailures.From(refused);

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return PharmacyFailures.LostRace(race, command.Pharmacy);

        LogRevoked(logger, command.Pharmacy.Value, command.Membership.Value);
        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The invitation of membership {Membership} to pharmacy {Pharmacy} is revoked.")]
    private static partial void LogRevoked(
        ILogger logger,
        Guid pharmacy,
        Guid membership);
}
