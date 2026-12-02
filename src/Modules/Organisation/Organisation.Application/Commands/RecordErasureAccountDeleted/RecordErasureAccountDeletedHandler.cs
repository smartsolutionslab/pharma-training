using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;

/// <summary>
/// Records the erasure's step <c>keycloak</c>, and with it forgets the person (#539), only once Keycloak has no account for
/// the person any more (#559): while it has one, the request is refused (<see cref="ErasureAccountExists"/>) and nothing
/// changes. A step already recorded stays as it was and Keycloak is not asked. An erasure that no longer knows its person
/// (its confirmation handled before #539) cannot be checked and is refused (<see cref="ErasurePersonUnknown"/>). A
/// failure of Keycloak throws, as it does in <see cref="Consumers.AccountDeletionRequestedV1Consumer"/>, so nothing is
/// recorded unchecked; a save that lost the race with that consumer answers the retryable concurrent save.
/// </summary>
public sealed class RecordErasureAccountDeletedHandler(IErasureStore erasures, IAccounts accounts, IOrganisationUnitOfWork unitOfWork, TimeProvider time)
    : ICommandHandler<RecordErasureAccountDeleted, Result<Unit, ApiError>>
{
    private readonly IErasureStore erasures = erasures;
    private readonly IAccounts accounts = accounts;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;

    public async Task<Result<Unit, ApiError>> HandleAsync(RecordErasureAccountDeleted command, CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await erasures.LoadAsync(command.Erasure, cancellationToken);
        if (!found.HasValue)
        {
            return Failure(ErasureFailures.NotFound(command.Erasure.Value));
        }

        var erasure = found.Value;
        if (erasure.HasCompleted(ErasureModule.Keycloak))
        {
            return Success(Unit.Value);
        }

        if (erasure.Person is not { } person)
        {
            return Failure(ErasureFailures.PersonUnknown());
        }

        if ((await accounts.FindAsync(person, cancellationToken)).HasValue)
        {
            return Failure(ErasureFailures.AccountExists());
        }

        erasure.CompleteStep(ErasureModule.Keycloak, Timestamp.From(time.GetUtcNow()));
        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure)
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            return Failure(ErasureFailures.LostRace(saved.Error));
        }

        return Success(Unit.Value);
    }
}
