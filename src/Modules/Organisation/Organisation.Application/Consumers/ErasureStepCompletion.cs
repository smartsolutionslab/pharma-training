using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// What every module's completion of an erasure does (#115, #706): the erasure records the module's step and the change is
/// committed. It is idempotent by the erasure's state: a step that is recorded already stays as it first arrived. An
/// erasure Organisation does not know records nothing, and the consumer logs it in its own words.
/// </summary>
public static partial class ErasureStepCompletion
{
    /// <summary>Records <paramref name="module"/>'s step of the erasure; false when no such erasure is logged.</summary>
    public static async Task<bool> RecordAsync(
        IErasureStore erasures,
        IOrganisationUnitOfWork unitOfWork,
        TimeProvider time,
        ErasureModule module,
        ErasureIdentifier id,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Ensure.That(erasures).IsNotNull();
        Ensure.That(unitOfWork).IsNotNull();
        Ensure.That(time).IsNotNull();
        Ensure.That(module).IsNotNull();
        Ensure.That(id).IsNotNull();
        Ensure.That(logger).IsNotNull();

        if (await erasures.LoadAsync(id, cancellationToken) is not { } erasure) return false;

        var recordedBefore = erasure.HasCompleted(module);
        erasure.CompleteStep(module, time.ToTimestamp());
        await unitOfWork.CommitAsync(cancellationToken);
        if (!recordedBefore)
        {
            LogStepCompleted(logger, erasure, module);
        }

        return true;
    }

    /// <summary>
    /// The one entry of a newly recorded step, whoever recorded it; written once the step is committed. It names the
    /// erasure, never its person.
    /// </summary>
    public static void LogStepCompleted(
        ILogger logger,
        Erasure erasure,
        ErasureModule module)
    {
        Ensure.That(logger).IsNotNull();
        Ensure.That(erasure).IsNotNull();
        Ensure.That(module).IsNotNull();

        StepCompleted(logger, module.Value, erasure.Id.Value, erasure.Steps.Count);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Module} of erasure {Erasure} is completed; {Steps} of its steps are recorded.")]
    private static partial void StepCompleted(
        ILogger logger,
        string module,
        Guid erasure,
        int steps);
}
