using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.EndMembership;

/// <summary>Ends the membership and announces it to other modules as MembershipEndedV1, in the same commit.</summary>
public sealed partial class EndMembershipHandler(
    IPharmacyStore pharmacies,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<EndMembershipHandler> logger)
    : ICommandHandler<EndMembership, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        EndMembership command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await pharmacies.LoadAsync(command.Pharmacy, cancellationToken) is not { } pharmacy)
        {
            return PharmacyFailures.NotFound(command.Pharmacy);
        }

        var access = pharmacy.Require(command.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        var ended = pharmacy.EndMembership(command.Membership, Timestamp.From(time.GetUtcNow()));
        if (ended is MembershipChangeError refused) return PharmacyFailures.From(refused);

        foreach (var membershipEnded in pharmacy.DomainEvents.OfType<MembershipEnded>())
        {
            await unitOfWork.PublishAsync(membershipEnded.ToIntegrationEvent());
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return PharmacyFailures.LostRace(race, command.Pharmacy);

        LogEnded(logger, command.Pharmacy.Value, command.Membership.Value);
        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Membership {Membership} of pharmacy {Pharmacy} is ended.")]
    private static partial void LogEnded(
        ILogger logger,
        Guid pharmacy,
        Guid membership);
}
