using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;

/// <summary>
/// Records the erasure's step <c>keycloak</c>, and with it forgets the person (#539), only once Keycloak has no account for
/// the person any more (#559): while it has one, the request is refused (<see cref="ErasureAccountExists"/>) and nothing
/// changes. A step already recorded stays as it was and Keycloak is not asked. An erasure that no longer knows its person
/// (its confirmation handled before #539) cannot be checked and is refused (<see cref="ErasurePersonUnknown"/>).
/// An erasure whose confirmation is not handled yet, Organisation's own step not recorded, is refused
/// (<see cref="ErasureConfirmationPending"/>, #573's review), since its hold on the person still matters. A
/// failure of Keycloak throws, as it does in <see cref="Consumers.AccountDeletionRequestedV1Consumer"/>, so nothing is
/// recorded unchecked; a save that lost the race with that consumer answers the retryable concurrent save.
/// </summary>
public sealed class RecordErasureAccountDeletedHandler(
    IErasureStore erasures,
    IAccounts accounts,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<RecordErasureAccountDeletedHandler> logger)
    : ICommandHandler<RecordErasureAccountDeleted, Result<Unit>>
{
    private readonly IErasureStore erasures = erasures;
    private readonly IAccounts accounts = accounts;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ILogger<RecordErasureAccountDeletedHandler> logger = logger;

    public async Task<Result<Unit>> HandleAsync(
        RecordErasureAccountDeleted command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (await erasures.LoadAsync(command.Erasure, cancellationToken) is not { } erasure)
        {
            return ErasureFailures.NotFound(command.Erasure);
        }

        if (erasure.HasCompleted(ErasureModule.Keycloak)) return Unit.Value;

        // Organisation forgets the person in the commit that records the confirmation and its own step. Before that, the
        // erasure's hold on the person is what refuses a second request and new invitations, so it is never let go early.
        if (!erasure.HasCompleted(ErasureModule.Organisation)) return ErasureFailures.ConfirmationPending();

        if (erasure.State is not PendingErasure { Person: var person }) return ErasureFailures.PersonUnknown();

        if (await accounts.FindAsync(person, cancellationToken) is not null) return ErasureFailures.AccountExists();

        erasure.CompleteStep(ErasureModule.Keycloak, Timestamp.From(time.GetUtcNow()));
        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return ErasureFailures.LostRace(race);
        }

        ErasureStepCompletion.LogStepCompleted(logger, erasure, ErasureModule.Keycloak);
        return Unit.Value;
    }
}
