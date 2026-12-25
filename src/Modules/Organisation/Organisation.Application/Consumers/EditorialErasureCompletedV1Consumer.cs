using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// Records Editorial's part of an erasure as its step <c>editorial</c> (#115). It is idempotent by the erasure's state:
/// a step that is recorded already stays as it first arrived. An erasure Organisation does not know is logged and dropped.
/// </summary>
public sealed partial class EditorialErasureCompletedV1Consumer(
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<EditorialErasureCompletedV1Consumer> logger)
{
    private readonly IErasureStore erasures = erasures;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ILogger<EditorialErasureCompletedV1Consumer> logger = logger;

    public async Task HandleAsync(
        EditorialErasureCompletedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.ErasureId).IsNotEmpty();

        var found = await erasures.LoadAsync(message.ToErasureId(), cancellationToken);
        if (found is not { } foundValue)
        {
            ErasureUnknown(logger, message.ErasureId);
            return;
        }

        foundValue.CompleteStep(ErasureModule.Editorial, time.ToTimestamp());
        await unitOfWork.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No erasure {Erasure} is logged; Editorial's completion is dropped.")]
    private static partial void ErasureUnknown(
        ILogger logger,
        Guid erasure);
}
