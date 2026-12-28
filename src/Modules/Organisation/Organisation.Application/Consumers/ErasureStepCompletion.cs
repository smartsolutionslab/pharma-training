using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// What every module's completion of an erasure does (#115, #706): the erasure records the module's step and the change is
/// committed. It is idempotent by the erasure's state: a step that is recorded already stays as it first arrived. An
/// erasure Organisation does not know records nothing, and the consumer logs it in its own words.
/// </summary>
public static class ErasureStepCompletion
{
    /// <summary>Records <paramref name="module"/>'s step of the erasure; false when no such erasure is logged.</summary>
    public static async Task<bool> RecordAsync(
        IErasureStore erasures,
        IOrganisationUnitOfWork unitOfWork,
        TimeProvider time,
        ErasureModule module,
        ErasureIdentifier id,
        CancellationToken cancellationToken)
    {
        Ensure.That(erasures).IsNotNull();
        Ensure.That(unitOfWork).IsNotNull();
        Ensure.That(time).IsNotNull();
        Ensure.That(module).IsNotNull();
        Ensure.That(id).IsNotNull();

        if (await erasures.LoadAsync(id, cancellationToken) is not { } erasure) return false;

        erasure.CompleteStep(module, time.ToTimestamp());
        await unitOfWork.CommitAsync(cancellationToken);
        return true;
    }
}
