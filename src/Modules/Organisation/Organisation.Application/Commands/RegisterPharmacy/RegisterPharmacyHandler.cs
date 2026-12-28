using Microsoft.Extensions.Logging;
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
public sealed partial class RegisterPharmacyHandler(
    IPharmacyStore pharmacies,
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<RegisterPharmacyHandler> logger)
    : ICommandHandler<RegisterPharmacy, Result<PharmacyIdentifier>>
{
    public async Task<Result<PharmacyIdentifier>> HandleAsync(
        RegisterPharmacy command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (command.FounderEmail.Verification != EmailVerification.Verified) return PharmacyFailures.EmailNotVerified();

        var held = await erasures.HoldPersonAsync(command.Founder, cancellationToken);
        if (held is LostRace race)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(race);
        }

        if (await erasures.FindPendingForAsync(command.Founder, cancellationToken) is not null)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.Pending();
        }

        var now = Timestamp.From(time.GetUtcNow());
        var pharmacy = Pharmacy.Register(
            PharmacyIdentifier.New(),
            command.Name,
            MembershipIdentifier.New(),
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
        LogRegistered(logger, pharmacy.Id.Value);
        return pharmacy.Id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pharmacy {Pharmacy} is registered.")]
    private static partial void LogRegistered(
        ILogger logger,
        Guid pharmacy);
}
