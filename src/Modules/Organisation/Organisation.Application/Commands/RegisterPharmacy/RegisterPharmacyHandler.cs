using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RegisterPharmacy;

/// <summary>
/// Registers the pharmacy and announces it and the founder's membership to other modules, in the same commit as the
/// pharmacy itself. While the founder's erasure is pending it answers 409 (<see cref="ErasurePending"/>, #513); the
/// founder is held first, so their erasure request and this registration commit one after the other.
/// </summary>
public sealed class RegisterPharmacyHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<RegisterPharmacy, Result<Guid, ApiError>>
{
    public async Task<Result<Guid, ApiError>> HandleAsync(
        RegisterPharmacy command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (!command.FounderEmail.IsVerified) return Failure(PharmacyFailures.EmailNotVerified());

        var held = await erasures.HoldPersonAsync(command.Founder, cancellationToken);
        if (held.IsFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(held.Error));
        }

        if ((await erasures.FindPendingForAsync(command.Founder, cancellationToken)).HasValue)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.Pending());
        }

        var now = Timestamp.From(time.GetUtcNow());
        var pharmacy = Pharmacy.Register(
            PharmacyId.New(),
            command.Name,
            MembershipId.New(),
            command.Founder,
            command.FounderName,
            command.FounderEmail.Value,
            command.FounderJobFunction,
            now);
        pharmacies.Add(pharmacy);

        foreach (var registered in pharmacy.DomainEvents.OfType<PharmacyRegistered>())
        {
            await unitOfWork.PublishAsync(registered.ToIntegrationEvent());
        }

        foreach (var started in pharmacy.DomainEvents.OfType<MembershipStarted>())
        {
            await unitOfWork.PublishAsync(started.ToIntegrationEvent());
        }

        await unitOfWork.CommitAsync(cancellationToken);
        return Success(pharmacy.Id.Value);
    }
}
